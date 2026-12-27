using System.Text.Json.Serialization;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Generation;

public sealed class GenerationConflictException() : Exception("Request state no longer permits this operation.");

public sealed record TokenEstimate([property: JsonRequired] long InputTokens, [property: JsonRequired] long OutputTokens)
{
    internal long Total => InputTokens < 0 || OutputTokens < 0 || InputTokens > long.MaxValue - OutputTokens
        ? throw new ArgumentOutOfRangeException(nameof(InputTokens)) : InputTokens + OutputTokens;
}

public sealed record QuotaPeriod(string Period, string PeriodId, DateTime StartsAt, DateTime EndsAt,
    long Limit, long Used, long Reserved, long Remaining);

public sealed record QuotaResult(bool Eligible, QuotaPeriod[] Periods,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ReservationId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReasonCode = null);

public sealed class QuotaService(IDbContextFactory<GatewayDbContext> factory)
{
    internal static (string Name, DateTime Start, DateTime End, long Limit)[] Periods(DateTime accepted, QuotaLimit limits)
    {
        if (accepted.Kind != DateTimeKind.Utc) throw new ArgumentException("Expected UTC.", nameof(accepted));
        var day = accepted.Date;
        var hour = day.AddHours(accepted.Hour);
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        return [("hour", hour, hour.AddHours(1), limits.HourLimit),
            ("day", day, day.AddDays(1), limits.DayLimit),
            ("week", monday, monday.AddDays(7), limits.WeekLimit)];
    }

    private static async Task EnsureBucketsAsync(GatewayDbContext db, Guid actor, Guid modelId,
        (string Name, DateTime Start, DateTime End, long Limit)[] periods, CancellationToken ct)
    {
        foreach (var p in periods)
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO backend.quota_buckets (user_id, model_id, period, starts_at, ends_at)
                VALUES ({actor}, {modelId}, {p.Name}, {p.Start}, {p.End})
                ON CONFLICT (user_id, model_id, period, starts_at) DO NOTHING
                """, ct);
    }

    private static QuotaPeriod[] Snapshot((string Name, DateTime Start, DateTime End, long Limit)[] periods,
        QuotaBucket[] buckets) => periods.Select(p =>
        {
            var b = buckets.SingleOrDefault(b => b.Period == p.Name && b.StartsAt == p.Start);
            var used = b?.UsedTokens ?? 0;
            var held = b?.ReservedTokens ?? 0;
            return new QuotaPeriod(p.Name, $"{p.Name}:{p.Start:yyyyMMddHH}", p.Start, p.End,
                p.Limit, used, held, Math.Max(0, Math.Max(0, p.Limit - used) - held));
        }).ToArray();

    // Caller supplies the authenticated administrator ID, never an ID from the request body.
    public async Task<QuotaPeriod[]?> ResetAsync(Guid administratorId, Guid userId, Guid modelId,
        string[] selected, CancellationToken ct)
    {
        if (selected is not { Length: >= 1 and <= 3 } ||
            selected.Any(p => p is not ("hour" or "day" or "week")) || selected.Distinct().Count() != selected.Length)
            throw new BadHttpRequestException("Invalid quota periods.");

        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var admin = await db.Users.AsNoTracking().Where(u => u.Id == administratorId &&
                u.Role == "administrator" && u.BlockedAt == null && u.DeletedAt == null && !u.MustChangePassword)
            .Select(u => new { u.IsPrimaryAdmin, u.DisplayName }).SingleOrDefaultAsync(ct)
            ?? throw new AccessDeniedException();
        var target = await db.Users.Where(u => u.Id == userId && u.DeletedAt == null)
            .Select(u => u.Role).SingleOrDefaultAsync(ct);
        if (target == null) return null;
        if (target == "administrator" && userId != administratorId && !admin.IsPrimaryAdmin)
            throw new AccessDeniedException();

        var limits = (await db.LockLimitsAsync(userId, modelId, modelId, ct)).SingleOrDefault();
        if (limits == null) return null;
        var now = await db.NowAsync(ct);
        var periods = Periods(now, limits);
        var toReset = periods.Where(p => selected.Contains(p.Name)).ToArray();
        await EnsureBucketsAsync(db, userId, modelId, toReset, ct);
        var buckets = await db.LockBucketsAsync(userId, modelId, now, ct);
        foreach (var p in toReset)
        {
            var bucket = buckets.Single(b => b.Period == p.Name && b.StartsAt == p.Start);
            bucket.UsedTokens = 0;
            bucket.LastResetAt = now;
        }
        var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync(ct);
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = administratorId, ActorLabel = admin.DisplayName, Action = "quota.reset",
            TargetKind = "user", TargetId = userId.ToString(), CreatedAt = now, ExpiresAt = now.AddSeconds(ttl),
            SafeDetails = System.Text.Json.JsonSerializer.Serialize(new { model_id = modelId, periods = selected })
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Snapshot(periods, buckets);
    }

    // Finalization holds the limit and bucket locks until usage and inbox entries commit together.
    internal static async Task WarnAsync(GatewayDbContext db, QuotaLimit limits, QuotaBucket[] buckets,
        CancellationToken ct)
    {
        var thresholds = await db.GatewaySettings.Select(s => s.QuotaWarningPercentages).SingleAsync(ct);
        var validThresholds = thresholds.Where(t => t is >= 1 and <= 100).Distinct().ToArray();
        var pending = new List<Notification>();
        foreach (var bucket in buckets)
        {
            var limit = bucket.Period switch
            {
                "hour" => limits.HourLimit, "day" => limits.DayLimit, "week" => limits.WeekLimit,
                _ => throw new InvalidOperationException("Unknown quota period.")
            };
            if (limit == 0) continue;
            var remaining = Math.Max(0m, (decimal)limit - bucket.UsedTokens - bucket.ReservedTokens);
            foreach (var threshold in validThresholds)
            {
                if (remaining * 100 > (decimal)limit * threshold) continue;
                pending.Add(new Notification { RecipientId = bucket.UserId, Kind = "quota_warning",
                    QuotaBucketId = bucket.Id, ThresholdPercent = threshold });
            }
        }
        if (pending.Count == 0) return;
        var ids = buckets.Select(b => b.Id).ToArray();
        var sent = await db.Notifications.Where(n => n.RecipientId == limits.UserId &&
                n.QuotaBucketId.HasValue && ids.Contains(n.QuotaBucketId.Value))
            .Select(n => new { n.QuotaBucketId, n.ThresholdPercent }).ToArrayAsync(ct);
        db.Notifications.AddRange(pending.Where(n => !sent.Any(s =>
            s.QuotaBucketId == n.QuotaBucketId && s.ThresholdPercent == n.ThresholdPercent)));
    }

    public Task<QuotaResult> CheckAsync(Guid requestId, Guid executionId, Guid modelId,
        TokenEstimate estimate, CancellationToken ct) => EvaluateAsync(requestId, executionId, modelId, estimate, false, ct);

    public Task<QuotaResult> ReserveAsync(Guid requestId, Guid executionId, Guid modelId,
        TokenEstimate estimate, CancellationToken ct) => EvaluateAsync(requestId, executionId, modelId, estimate, true, ct);

    private async Task<QuotaResult> EvaluateAsync(Guid requestId, Guid executionId, Guid modelId,
        TokenEstimate estimate, bool reserve, CancellationToken ct)
    {
        var total = estimate.Total;
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var (request, receipt) = await db.LockRequestAsync(requestId, ct) ?? throw new GenerationConflictException();
        if (request.Status != "processing" || request.ExecutionId != executionId ||
            (request.SelectedModelId is { } selected && selected != modelId))
            throw new GenerationConflictException();

        var old = await db.QuotaReservations.SingleOrDefaultAsync(r => r.RequestId == requestId, ct);
        var same = old is not null && old.ModelId == modelId && old.InputEstimate == estimate.InputTokens &&
            old.OutputEstimate == estimate.OutputTokens;
        if (old is { State: not "active" } || (request.DispatchId.HasValue && !same))
            throw new GenerationConflictException();

        var actor = receipt.ActorId;
        var at = receipt.AcceptedAt;
        var limits = await db.LockLimitsAsync(actor, modelId, old?.ModelId ?? modelId, ct);
        var limit = limits.SingleOrDefault(l => l.ModelId == modelId);
        if (request.DeadlineAt <= await db.NowAsync(ct)) throw new GenerationConflictException();
        if (limit is null) return new(false, [], ReasonCode: "QUOTA_EXCEEDED");

        var periods = Periods(at, limit);
        if (reserve) await EnsureBucketsAsync(db, actor, modelId, periods, ct);

        // All participating limit rows are already locked in model order.
        var buckets = await db.LockBucketsAsync(actor, modelId, at, ct);
        var previous = old is null ? [] : await ItemsAsync(db, old, actor, at, ct);
        if (request.DeadlineAt <= await db.NowAsync(ct)) throw new GenerationConflictException();

        var snapshot = Snapshot(periods, buckets);
        if (same) return new(true, snapshot, old!.Id);
        var own = old?.ModelId == modelId ? checked(old.InputEstimate + old.OutputEstimate) : 0;
        var fits = snapshot.All(p => p.Limit - (decimal)p.Used - p.Reserved + own >= total);
        if (!fits || !reserve) return new(fits, snapshot, ReasonCode: fits ? null : "QUOTA_EXCEEDED");

        if (old is not null)
        {
            foreach (var (bucket, item) in previous) bucket.ReservedTokens -= item.ReservedTokens;
            db.QuotaReservations.Remove(old);
            await db.SaveChangesAsync(ct);
        }

        var reservation = new QuotaReservation
        {
            Id = Guid.NewGuid(), RequestId = requestId, ModelId = modelId, State = "active",
            InputEstimate = estimate.InputTokens, OutputEstimate = estimate.OutputTokens
        };
        db.QuotaReservations.Add(reservation);
        if (buckets.Length != 3) throw new InvalidOperationException("Incomplete quota periods.");
        foreach (var bucket in buckets)
        {
            bucket.ReservedTokens = checked(bucket.ReservedTokens + total);
            db.QuotaReservationItems.Add(new QuotaReservationItem
            {
                ReservationId = reservation.Id, BucketId = bucket.Id, ReservedTokens = total
            });
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(true, Snapshot(periods, buckets), reservation.Id);
    }

    internal static async Task<(QuotaBucket Bucket, QuotaReservationItem Item)[]> ItemsAsync(
        GatewayDbContext db, QuotaReservation reservation, Guid actor, DateTime acceptedAt, CancellationToken ct)
    {
        var buckets = await db.LockBucketsAsync(actor, reservation.ModelId, acceptedAt, ct);
        var items = await db.QuotaReservationItems.AsNoTracking()
            .Where(item => item.ReservationId == reservation.Id).ToDictionaryAsync(i => i.BucketId, ct);
        var expected = checked(reservation.InputEstimate + reservation.OutputEstimate);
        if (items.Count != 3 || buckets.Length != 3 || buckets.Select(b => b.Period).Distinct().Count() != 3 ||
            buckets.Any(b => !items.TryGetValue(b.Id, out var item) || item.ReservedTokens != expected ||
                b.ReservedTokens < expected))
            throw new InvalidOperationException("Inconsistent quota reservation.");
        return buckets.Select(b => (b, items[b.Id])).ToArray();
    }
}
