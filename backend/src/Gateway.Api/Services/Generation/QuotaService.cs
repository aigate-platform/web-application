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
        if (reserve)
        {
            foreach (var p in periods)
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO backend.quota_buckets (user_id, model_id, period, starts_at, ends_at)
                    VALUES ({actor}, {modelId}, {p.Name}, {p.Start}, {p.End})
                    ON CONFLICT (user_id, model_id, period, starts_at) DO NOTHING
                    """, ct);
        }

        // All participating limit rows are already locked in model order.
        var buckets = await db.LockBucketsAsync(actor, modelId, at, ct);
        var previous = old is null ? [] : await ItemsAsync(db, old, actor, at, ct);
        if (request.DeadlineAt <= await db.NowAsync(ct)) throw new GenerationConflictException();

        QuotaPeriod[] Snapshot() => periods.Select(p =>
        {
            var b = buckets.SingleOrDefault(b => b.Period == p.Name && b.StartsAt == p.Start);
            var used = b?.UsedTokens ?? 0;
            var held = b?.ReservedTokens ?? 0;
            return new QuotaPeriod(p.Name, $"{p.Name}:{p.Start:yyyyMMddHH}", p.Start, p.End,
                p.Limit, used, held, Math.Max(0, Math.Max(0, p.Limit - used) - held));
        }).ToArray();

        var snapshot = Snapshot();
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
        return new(true, Snapshot(), reservation.Id);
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
