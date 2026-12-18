using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.DataAccess.Repositories;

public sealed record LockedRequest(GenerationRequest Request, RequestAccounting Receipt);

public static class GenerationRows
{
    public static Task<DateTime> NowAsync(this GatewayDbContext db, CancellationToken ct) =>
        db.Database.SqlQueryRaw<DateTime>("""SELECT clock_timestamp() AS "Value" """).SingleAsync(ct);

    public static async Task LockAccessAsync(this GatewayDbContext db, CancellationToken ct)
    {
        RequireTransaction(db);
        await db.AccessGates.FromSqlRaw("SELECT * FROM backend.access_gate FOR UPDATE").SingleAsync(ct);
    }

    public static async Task<LockedRequest?> LockRequestAsync(this GatewayDbContext db, Guid id, CancellationToken ct)
    {
        RequireTransaction(db);
        var request = await db.Requests.FromSql($"SELECT * FROM backend.requests WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
        if (request is null) return null;
        var receipt = await db.RequestAccounting.FromSql(
            $"SELECT * FROM backend.request_accounting WHERE request_id = {id} FOR UPDATE").SingleAsync(ct);
        if (receipt.Status != request.Status)
            throw new InvalidOperationException("Request status differs from its receipt.");
        return new LockedRequest(request, receipt);
    }

    public static async Task<QuotaLimit[]> LockLimitsAsync(this GatewayDbContext db, Guid user,
        Guid first, Guid second, CancellationToken ct)
    {
        RequireTransaction(db);
        return await db.QuotaLimits.FromSql($"""
            SELECT * FROM backend.quota_limits WHERE user_id = {user}
              AND model_id IN ({first}, {second}) ORDER BY model_id FOR UPDATE
            """).ToArrayAsync(ct);
    }

    public static async Task<QuotaBucket[]> LockBucketsAsync(this GatewayDbContext db,
        Guid user, Guid model, DateTime acceptedAt, CancellationToken ct)
    {
        RequireTransaction(db);
        return await db.QuotaBuckets.FromSql($"""
            SELECT * FROM backend.quota_buckets WHERE user_id = {user} AND model_id = {model}
                AND starts_at <= {acceptedAt} AND ends_at > {acceptedAt}
            ORDER BY period, id FOR UPDATE
            """).ToArrayAsync(ct);
    }

    private static void RequireTransaction(GatewayDbContext db)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Row locks require an active transaction.");
    }
}
