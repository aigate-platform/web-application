using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Gateway.Api.Services.Settings;

internal sealed class SettingsInitializer(GatewayDbContext database)
{
    public async Task<bool> InitializeAsync(CancellationToken cancellationToken)
    {
        if (await database.GatewaySettings.AnyAsync(cancellationToken))
            return false;

        var defaults = new GatewaySettings
        {
            SystemPrompt = "Ты — помощник AI-шлюза. Отвечай на вопрос пользователя на языке запроса.",
            LibraryLimitBytes = 20_000_000_000L,
            MaxFileBytes = 10_000_000L,
            MaxAttachments = 10,
            Compression = """{"enabled":true,"mode":"gentle"}""",
            CavemanMode = "lite",
            ChatRetentionSeconds = 30 * 86_400L,
            IncidentRetentionSeconds = 90 * 86_400L,
            AuditRetentionSeconds = 180 * 86_400L,
            ContextRetentionSeconds = 90 * 86_400L,
            QuotaWarningPercentages = [20, 10],
            QuotaTimezone = "UTC"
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
