using System.ComponentModel.DataAnnotations.Schema;
using Gateway.DataAccess.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Gateway.DataAccess.Repositories;

public sealed record UsagePosition(DateTime StartsAt, Guid? ModelId);

// PostgreSQL sums bigint into numeric. Keep integral totals exact even across many users.
public sealed record UsageTotals(
    [property: Column("starts_at")] DateTime StartsAt,
    [property: Column("model_id")] Guid? ModelId,
    [property: Column("actual_input")] decimal ActualInput,
    [property: Column("actual_output")] decimal ActualOutput,
    [property: Column("estimated_input")] decimal EstimatedInput,
    [property: Column("estimated_output")] decimal EstimatedOutput,
    [property: Column("unknown_count")] long UnknownCount,
    [property: Column("completed_count")] long CompletedCount,
    [property: Column("failed_count")] long FailedCount,
    [property: Column("accepted_count")] long AcceptedCount);

public static class UsageRepository
{
    // Receipts survive chat cleanup. A failed request may have technical usage but no personal charge.
    public static Task<UsageTotals[]> ReadUsageAsync(this GatewayDbContext db, DateTime from, DateTime to,
        string groupBy, Guid? userId, Guid? modelId, UsagePosition? after, int take, CancellationToken ct) =>
        db.Database.SqlQuery<UsageTotals>($"""
            WITH totals AS (
                SELECT date_trunc({groupBy}, accepted_at, 'UTC') AS starts_at, model_id,
                    COALESCE(sum(input_tokens) FILTER (WHERE status = 'completed' AND usage_kind = 'actual'), 0) AS actual_input,
                    COALESCE(sum(output_tokens) FILTER (WHERE status = 'completed' AND usage_kind = 'actual'), 0) AS actual_output,
                    COALESCE(sum(input_tokens) FILTER (WHERE status = 'completed' AND usage_kind = 'estimated'), 0) AS estimated_input,
                    COALESCE(sum(output_tokens) FILTER (WHERE status = 'completed' AND usage_kind = 'estimated'), 0) AS estimated_output,
                    -- An estimate on failure is neither provider usage nor a charged estimate.
                    count(*) FILTER (WHERE attempted AND (usage_kind = 'unknown'
                        OR (status = 'failed' AND usage_kind = 'estimated'))) AS unknown_count,
                    count(*) FILTER (WHERE status = 'completed') AS completed_count,
                    count(*) FILTER (WHERE status = 'failed') AS failed_count,
                    count(*) AS accepted_count
                FROM backend.request_accounting
                WHERE accepted_at >= {from} AND accepted_at < {to}
                  AND ({userId}::uuid IS NULL OR actor_id = {userId})
                  AND ({modelId}::uuid IS NULL OR model_id = {modelId})
                GROUP BY 1, 2
            )
            SELECT * FROM totals
            WHERE {after?.StartsAt}::timestamptz IS NULL OR starts_at < {after?.StartsAt}
               OR (starts_at = {after?.StartsAt} AND model_id IS NOT NULL
                   AND ({after?.ModelId}::uuid IS NULL OR model_id > {after?.ModelId}))
            ORDER BY starts_at DESC, model_id ASC NULLS FIRST
            LIMIT {take}
            """).ToArrayAsync(ct);
}
