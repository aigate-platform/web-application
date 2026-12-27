using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Gateway.Api.Services.Settings;

internal sealed class SettingsInitializer(GatewayDbContext database)
{
    internal static readonly System.Text.Json.JsonElement Profile = ReadProfile();

    private static System.Text.Json.JsonElement ReadProfile()
    {
        using var stream = typeof(SettingsInitializer).Assembly.GetManifestResourceStream("mvp-settings.json")!;
        return System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(stream);
    }

    public async Task<bool> InitializeAsync(CancellationToken cancellationToken)
    {
        if (await database.GatewaySettings.AnyAsync(cancellationToken))
            return false;

        var files = Profile.GetProperty("file_limits");
        var quota = Profile.GetProperty("quota");
        var compression = Profile.GetProperty("compression");
        long Seconds(string name) => checked(Profile.GetProperty("retention_days").GetProperty(name).GetInt64() * 86400);
        var defaults = new GatewaySettings
        {
            SystemPrompt = "Ты — помощник AI-шлюза. Отвечай на вопрос пользователя на языке запроса.",
            LibraryLimitBytes = files.GetProperty("max_user_bytes").GetInt64(),
            MaxFileBytes = files.GetProperty("max_file_bytes").GetInt64(),
            MaxAttachments = files.GetProperty("max_attachments").GetInt32(),
            Compression = System.Text.Json.JsonSerializer.Serialize(new { enabled = true, mode = compression.GetProperty("default") }),
            CavemanMode = compression.GetProperty("caveman_default").GetString()!,
            ChatRetentionSeconds = Seconds("deleted_chats_projects_files_kb"),
            IncidentRetentionSeconds = Seconds("incidents_context"),
            AuditRetentionSeconds = Seconds("audit"),
            ContextRetentionSeconds = Seconds("incidents_context"),
            QuotaWarningPercentages = quota.GetProperty("warnings_remaining_percent").EnumerateArray().Select(p => p.GetInt32()).ToArray(),
            QuotaTimezone = quota.GetProperty("timezone").GetString()!
        };

        database.GatewaySettings.Add(defaults);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
                { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "pk_settings" })
        {
            database.Entry(defaults).State = EntityState.Detached;
            return false;
        }
    }
}
