using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services;

// Recheck the exact session inside the transaction that reads or changes accounting data.
internal static class AccountingAccess
{
    internal static async Task<User> RequireAsync(GatewayDbContext db, CurrentUser actor, TimeProvider clock,
        bool administrator, CancellationToken ct)
    {
        var session = await new SessionRepository(db).ProfileAsync(actor.UserId, actor.SessionId,
            clock.GetUtcNow().UtcDateTime, ct);
        if (session == null || session.User.MustChangePassword ||
            administrator && (actor.Role != "administrator" || session.User.Role != "administrator"))
            throw new AccessDeniedException();
        return session.User;
    }
}

public sealed class UsageService(GatewayDbContext db, CurrentUser user, IDataProtectionProvider protection,
    TimeProvider clock)
{
    public async Task<UsageReport> PersonalAsync(UsageQuery query, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await AccountingAccess.RequireAsync(db, user, clock, false, ct);
        var report = await ReportAsync(query, user.UserId, false, ct);
        await tx.CommitAsync(ct);
        return report;
    }

    public async Task<UsageReport> OrganizationAsync(UsageQuery query, Guid? userId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var admin = await AccountingAccess.RequireAsync(db, user, clock, true, ct);
        var report = await ReportAsync(query, userId, true, ct);
        var now = await db.NowAsync(ct);
        var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync(ct);
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = admin.Id, ActorLabel = admin.DisplayName, Action = "usage.read", TargetKind = "usage",
            TargetId = userId?.ToString() ?? "organization", CreatedAt = now, ExpiresAt = now.AddSeconds(ttl)
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return report;
    }

    private static DateTime ParseInstant(string value) =>
        DateTimeOffset.TryParseExact(value,
            ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
             "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"],
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
            ? time.UtcDateTime : throw new BadHttpRequestException("Invalid timestamp.");

    private async Task<UsageReport> ReportAsync(UsageQuery query, Guid? userId, bool organization, CancellationToken ct)
    {
        var from = ParseInstant(query.From);
        var to = ParseInstant(query.To);
        if (from >= to) throw new BadHttpRequestException("Invalid usage interval.");
        var duration = query.GroupBy switch
        {
            "hour" => TimeSpan.FromHours(1),
            "day" => TimeSpan.FromDays(1),
            "week" => TimeSpan.FromDays(7),
            _ => throw new BadHttpRequestException("Invalid usage grouping.")
        };
        // A cursor is valid only for the same caller, endpoint, time window and filters.
        var protector = protection.CreateProtector("Gateway.Usage.v1",
            $"{user.UserId}:{organization}:{userId}:{from.Ticks}:{to.Ticks}:{query.GroupBy}:{query.ModelId}");
        UsagePosition? after = null;
        if (query.Cursor != null)
        {
            try
            {
                after = JsonSerializer.Deserialize<UsagePosition>(protector.Unprotect(query.Cursor))
                    ?? throw new BadHttpRequestException("Invalid usage cursor.");
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException)
            {
                throw new BadHttpRequestException("Invalid usage cursor.");
            }
        }

        // PostgreSQL stores microseconds. Round both exclusive-end interval bounds up before binding.
        static DateTime Bound(DateTime instant)
        {
            long remainder = instant.Ticks % TimeSpan.TicksPerMicrosecond;
            if (remainder == 0) return instant;
            var delta = TimeSpan.TicksPerMicrosecond - remainder;
            return instant.Ticks > DateTime.MaxValue.Ticks - delta ? DateTime.MaxValue : instant.AddTicks(delta);
        }
        var page = await db.ReadUsageAsync(Bound(from), Bound(to), query.GroupBy, userId, query.ModelId,
            after, query.Limit + 1, ct);
        var items = page.Take(query.Limit).Select(row => new UsageBucket(row.ModelId, organization ? userId : null,
            row.StartsAt, row.StartsAt + duration, row.ActualInput, row.ActualOutput, row.EstimatedInput,
            row.EstimatedOutput, row.UnknownCount, row.CompletedCount, row.FailedCount, row.AcceptedCount)).ToArray();
        var next = page.Length > query.Limit
            ? protector.Protect(JsonSerializer.Serialize(new UsagePosition(items[^1].StartsAt, items[^1].ModelId)))
            : null;
        return new UsageReport(from, to, query.GroupBy, items, next);
    }
}
