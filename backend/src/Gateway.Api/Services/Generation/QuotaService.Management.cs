using System.Data;
using System.Text.Json;
using Gateway.Api.Contracts;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Generation;

public sealed partial class QuotaService
{
    internal async Task<QuotaList> ListMineAsync(Guid userId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var result = await ReadAsync(db, userId, await db.NowAsync(ct), ct);
        await tx.CommitAsync(ct);
        return result;
    }

    internal async Task<QuotaList?> ListForAdminAsync(Guid administratorId, Guid userId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var label = await ActiveAdmins(db).Where(u => u.Id == administratorId)
            .Select(u => u.DisplayName).SingleOrDefaultAsync(ct) ?? throw new AccessDeniedException();
        if (!await db.Users.AnyAsync(u => u.Id == userId && u.DeletedAt == null, ct)) return null;
        var now = await db.NowAsync(ct);
        var result = await ReadAsync(db, userId, now, ct);
        await AuditQuotaAsync(db, administratorId, label, userId, "quota.read", now, new { }, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return result;
    }

    // Both queries share a snapshot. Reading an unused period must not create a bucket.
    private static async Task<QuotaList> ReadAsync(GatewayDbContext db, Guid userId, DateTime now, CancellationToken ct)
    {
        var limits = await db.QuotaLimits.AsNoTracking().Where(l => l.UserId == userId)
            .OrderBy(l => l.ModelId).ToArrayAsync(ct);
        var buckets = await db.QuotaBuckets.AsNoTracking()
            .Where(b => b.UserId == userId && b.StartsAt <= now && now < b.EndsAt).ToArrayAsync(ct);
        var byModel = buckets.ToLookup(b => b.ModelId);
        return new(limits.Select(l => new ModelQuota(l.ModelId,
            Snapshot(Periods(now, l), byModel[l.ModelId].ToArray()))).ToArray());
    }

    internal async Task<QuotaPeriod[]?> SetAsync(Guid administratorId, Guid userId, Guid modelId,
        QuotaLimits input, CancellationToken ct)
    {
        if (input.Hour < 0 || input.Day < 0 || input.Week < 0)
            throw new BadHttpRequestException("Negative quota limit.");

        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var label = await AuthorizeQuotaWriteAsync(db, administratorId, userId, ct);
        if (label == null || !await db.Models.AnyAsync(m => m.Id == modelId, ct)) return null;

        // The access gate also serializes first assignments, where no limit row exists to lock yet.
        var limit = (await db.LockLimitsAsync(userId, modelId, modelId, ct)).SingleOrDefault();
        if (limit == null)
        {
            limit = new QuotaLimit { UserId = userId, ModelId = modelId };
            db.QuotaLimits.Add(limit);
        }
        var now = await db.NowAsync(ct);
        var buckets = await db.LockBucketsAsync(userId, modelId, now, ct);
        limit.HourLimit = input.Hour;
        limit.DayLimit = input.Day;
        limit.WeekLimit = input.Week;
        limit.UpdatedAt = now;
        if (buckets.Length > 0) await WarnAsync(db, limit, buckets, ct);
        await AuditQuotaAsync(db, administratorId, label, userId, "quota.set", now,
            new { model_id = modelId, hour = input.Hour, day = input.Day, week = input.Week }, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Snapshot(Periods(now, limit), buckets);
    }

    private static IQueryable<User> ActiveAdmins(GatewayDbContext db) =>
        db.Users.Where(u => u.Role == "administrator" && u.BlockedAt == null && u.DeletedAt == null &&
            !u.MustChangePassword);

    private static async Task<string?> AuthorizeQuotaWriteAsync(GatewayDbContext db, Guid administratorId,
        Guid userId, CancellationToken ct)
    {
        await db.LockAccessAsync(ct);
        var admin = await ActiveAdmins(db).Where(u => u.Id == administratorId)
            .Select(u => new { u.IsPrimaryAdmin, u.DisplayName }).SingleOrDefaultAsync(ct)
            ?? throw new AccessDeniedException();
        var targetRole = await db.Users.Where(u => u.Id == userId && u.DeletedAt == null)
            .Select(u => u.Role).SingleOrDefaultAsync(ct);
        if (targetRole == "administrator" && !admin.IsPrimaryAdmin) throw new AccessDeniedException();
        return targetRole == null ? null : admin.DisplayName;
    }

    private static async Task AuditQuotaAsync(GatewayDbContext db, Guid actorId, string label, Guid target,
        string action, DateTime now, object details, CancellationToken ct)
    {
        var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync(ct);
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = actorId, ActorLabel = label, Action = action, TargetKind = "user", TargetId = target.ToString(),
            CreatedAt = now, ExpiresAt = now.AddSeconds(ttl), SafeDetails = JsonSerializer.Serialize(details)
        });
    }
}
