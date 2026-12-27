using System.Text.Json;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Settings;

// Bound from trusted deployment configuration. No match means no provider access.
internal sealed class ProviderProfile
{
    public string DeploymentType { get; set; } = "";
    public string BaseUrl { get; set; } = "";
    public string ProviderModelId { get; set; } = "";
    public string TokenizerProfile { get; set; } = "";
    public int ContextWindow { get; set; }
    public string OutputLimitField { get; set; } = "max_tokens";
    public bool Temperature { get; set; }
    public bool TopP { get; set; }
}

internal static class CatalogPolicy
{
    internal static BadHttpRequestException Invalid() => new("Invalid catalog settings.");

    internal static void Fields(JsonElement input, bool allowEmpty, params string[] allowed)
    {
        if (input.ValueKind != JsonValueKind.Object) throw Invalid();
        var seen = new HashSet<string>();
        foreach (var field in input.EnumerateObject())
            if (!allowed.Contains(field.Name) || !seen.Add(field.Name) || field.Value.ValueKind == JsonValueKind.Null)
                throw Invalid();
        if (!allowEmpty && seen.Count == 0) throw Invalid();
    }

    internal static string Text(this JsonElement input, string name, int max = int.MaxValue)
    {
        if (!input.TryGetProperty(name, out var item) || item.ValueKind != JsonValueKind.String ||
            item.GetString() is not { } value || string.IsNullOrWhiteSpace(value) || value.Length > max ||
            value.Any(char.IsControl)) throw Invalid();
        return value;
    }

    internal static bool Boolean(this JsonElement input, string name) =>
        input.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? v.GetBoolean() : throw Invalid();

    internal static int Positive(this JsonElement input, string name) =>
        input.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number &&
        v.TryGetInt32(out var value) && value > 0 ? value : throw Invalid();

    internal static decimal Number(JsonElement item, decimal max) =>
        item.ValueKind == JsonValueKind.Number && item.TryGetDecimal(out var d) && d >= 0 && d <= max
            ? d : throw Invalid();

    internal static async Task<string> RequireAdminAsync(GatewayDbContext db, Guid id, CancellationToken ct)
    {
        await db.LockAccessAsync(ct);
        return await db.Users.Where(u => u.Id == id && u.Role == "administrator" && u.DeletedAt == null &&
            u.BlockedAt == null && !u.MustChangePassword).Select(u => u.DisplayName).SingleOrDefaultAsync(ct)
            ?? throw new AccessDeniedException();
    }

    internal static async Task AuditAsync(GatewayDbContext db, Guid actor, string label, string action,
        string target, CancellationToken ct)
    {
        var now = await db.NowAsync(ct);
        var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync(ct);
        db.AuditEvents.Add(new AuditEvent { ActorId = actor, ActorLabel = label, Action = action,
            TargetKind = target == "singleton" ? "settings" : "model", TargetId = target,
            CreatedAt = now, ExpiresAt = now.AddSeconds(ttl) });
    }

    internal static void ValidateProfile(Model m, ProviderProfile[] profiles)
    {
        if (m.DeploymentType is not ("local" or "external") ||
            !Uri.TryCreate(m.BaseUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            uri.AbsolutePath.TrimEnd('/').EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase) ||
            m.BaseUrl.Contains('\\') || m.DeploymentType == "local" && uri.Port != 8080 ||
            m.MaxInputTokens > m.ContextWindow || m.MaxOutputTokens > m.ContextWindow ||
            m.DeploymentType == "external" && m.ApiKeyCiphertext == null) throw Invalid();
        using var doc = JsonDocument.Parse(m.GenerationParameters);
        var options = doc.RootElement;
        Fields(options, true, "output_limit_field", "temperature", "top_p");
        var field = options.TryGetProperty("output_limit_field", out _) ? options.Text("output_limit_field") : "max_tokens";
        var temp = options.TryGetProperty("temperature", out var t);
        var top = options.TryGetProperty("top_p", out var p);
        if (temp) Number(t, 2);
        if (top) Number(p, 1);
        if (field is not ("max_tokens" or "max_completion_tokens") ||
            !profiles.Any(profile => profile.DeploymentType == m.DeploymentType && profile.BaseUrl == m.BaseUrl &&
                profile.ProviderModelId == m.ProviderModelId && profile.TokenizerProfile == m.TokenizerProfile &&
                profile.ContextWindow >= m.ContextWindow && profile.OutputLimitField == field &&
                (!temp || profile.Temperature) && (!top || profile.TopP))) throw Invalid();
    }
}
