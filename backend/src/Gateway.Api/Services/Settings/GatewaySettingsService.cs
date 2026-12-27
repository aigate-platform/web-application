using System.Text.Json;
using Gateway.Api.Contracts;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Microsoft.EntityFrameworkCore;
using static Gateway.Api.Services.Settings.CatalogPolicy;

namespace Gateway.Api.Services.Settings;

public sealed class GatewaySettingsService(IDbContextFactory<GatewayDbContext> factory)
{
    internal async Task<AdminSettings> AdminAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return AdminSettings.From(await db.GatewaySettings.AsNoTracking().SingleAsync(ct));
    }

    internal async Task<ClientSettings> ClientAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var limits = await db.GatewaySettings.Select(s => new FileLimits(s.LibraryLimitBytes, s.MaxFileBytes,
            s.MaxAttachments)).SingleAsync(ct);
        return new(limits, ["txt", "md", "csv", "docx", "xlsx", "pdf", "png", "jpg", "jpeg"]);
    }

    internal async Task<InternalSettings> InternalAsync(bool routing, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var s = await db.GatewaySettings.AsNoTracking().SingleAsync(ct);
        var models = routing ? await ExecutionService.ReadModelsAsync(db.Models.Where(m => m.Enabled), ct) : null;
        await tx.CommitAsync(ct);
        return new(FileLimits.From(s), JsonSerializer.Deserialize<JsonElement>(s.Compression),
            s.ChatRetentionSeconds, s.CavemanMode, s.ConfigVersion, models);
    }

    internal async Task<AdminSettings> UpdateAsync(Guid actor, JsonElement patch, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var label = await RequireAdminAsync(db, actor, ct);
        var settings = await db.GatewaySettings.SingleAsync(ct);
        Fields(patch, false, "file_limits", "compression", "system_prompt", "retention",
            "quota_warning_percentages", "caveman_mode");
        if (patch.TryGetProperty("file_limits", out var files))
        {
            Fields(files, false, "max_user_bytes", "max_file_bytes", "max_attachments");
            long Bytes(string name) => files.TryGetProperty(name, out var item) &&
                item.ValueKind == JsonValueKind.Number && item.TryGetInt64(out var n) && n > 0 ? n : throw Invalid();
            settings.LibraryLimitBytes = Bytes("max_user_bytes");
            settings.MaxFileBytes = Bytes("max_file_bytes");
            settings.MaxAttachments = files.Positive("max_attachments");
            if (settings.MaxFileBytes > settings.LibraryLimitBytes) throw Invalid();
        }
        if (patch.TryGetProperty("compression", out var compression))
        {
            Fields(compression, false, "enabled", "mode", "parameters");
            compression.Boolean("enabled");
            if (compression.Text("mode") is not ("gentle" or "medium" or "strong")) throw Invalid();
            if (compression.TryGetProperty("parameters", out var parameters)) Fields(parameters, true);
            settings.Compression = compression.GetRawText();
        }
        if (patch.TryGetProperty("system_prompt", out var prompt))
            settings.SystemPrompt = prompt.ValueKind == JsonValueKind.String && !prompt.GetString()!.Contains('\0')
                ? prompt.GetString()! : throw Invalid();
        if (patch.TryGetProperty("retention", out var retention))
        {
            Fields(retention, false, "chat_retention_seconds", "incident_retention_seconds",
                "audit_retention_seconds", "sent_context_retention_seconds");
            settings.ChatRetentionSeconds = retention.Positive("chat_retention_seconds");
            settings.IncidentRetentionSeconds = retention.Positive("incident_retention_seconds");
            settings.AuditRetentionSeconds = retention.Positive("audit_retention_seconds");
            settings.ContextRetentionSeconds = retention.Positive("sent_context_retention_seconds");
        }
        if (patch.TryGetProperty("quota_warning_percentages", out var percentages))
        {
            if (percentages.ValueKind != JsonValueKind.Array) throw Invalid();
            var values = percentages.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Number &&
                e.TryGetInt32(out var n) && n is >= 1 and <= 100 ? n : throw Invalid()).ToArray();
            if (values.Distinct().Count() != values.Length) throw Invalid();
            settings.QuotaWarningPercentages = values;
        }
        if (patch.TryGetProperty("caveman_mode", out _))
        {
            settings.CavemanMode = patch.Text("caveman_mode");
            if (settings.CavemanMode is not ("off" or "lite" or "medium" or "strong")) throw Invalid();
        }
        settings.UpdatedBy = actor;
        await AuditAsync(db, actor, label, "settings.update", "singleton", ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return AdminSettings.From(settings);
    }
}
