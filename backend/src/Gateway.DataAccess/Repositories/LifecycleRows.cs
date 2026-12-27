using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.DataAccess.Repositories;

public enum LifecycleParticipant { File, Ml }

public static class LifecycleRows
{
    // Add this row to the caller's hide/purge transaction. Never wait for a remote response under a row lock.
    public static LifecycleOperation EnqueueLifecycle(this GatewayDbContext db, string action, string kind,
        Guid target, DateTime deadline, bool requireFile, bool requireMl, string scope = "{}")
    {
        if (action is not ("hide" or "purge") ||
            kind is not ("chat" or "project" or "personal_user" or "message" or "file") ||
            target == Guid.Empty || deadline.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Invalid lifecycle target or deadline.");
        var operation = new LifecycleOperation { Id = Guid.NewGuid(), Action = action, TargetKind = kind,
            TargetId = target, DeadlineAt = deadline, TargetScope = scope,
            FileState = requireFile ? "pending" : "not_needed", MlState = requireMl ? "pending" : "not_needed" };
        db.LifecycleOperations.Add(operation);
        return operation;
    }

    public static Task<bool> StartLifecycleAsync(this IDbContextFactory<GatewayDbContext> factory, Guid id, CancellationToken ct) =>
        TransitionAsync(factory, id, null, null, ct);

    public static Task<bool> AcknowledgeLifecycleAsync(this IDbContextFactory<GatewayDbContext> factory, Guid id,
        LifecycleParticipant participant, Guid responseId, bool completed, CancellationToken ct,
        Func<GatewayDbContext, LifecycleOperation, CancellationToken, Task<bool>>? beforeComplete = null)
    {
        if (id != responseId || !Enum.IsDefined(participant)) return Task.FromResult(false);
        return TransitionAsync(factory, id, participant, completed, ct, beforeComplete);
    }

    public static async Task<int> ExpireLifecycleAsync(this IDbContextFactory<GatewayDbContext> factory,
        CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = await db.NowAsync(ct);
        return await db.LifecycleOperations.Where(o => (o.State == "pending" || o.State == "processing") &&
            o.DeadlineAt <= now).ExecuteUpdateAsync(set => set.SetProperty(o => o.State, "failed")
                .SetProperty(o => o.ErrorCode, "DEADLINE_EXCEEDED").SetProperty(o => o.FinishedAt, now), ct);
    }

    private static async Task<bool> TransitionAsync(IDbContextFactory<GatewayDbContext> factory, Guid id,
        LifecycleParticipant? participant, bool? completed, CancellationToken ct,
        Func<GatewayDbContext, LifecycleOperation, CancellationToken, Task<bool>>? beforeComplete = null)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (beforeComplete != null) await db.LockAccessAsync(ct);
        var row = await db.LifecycleOperations.FromSql(
            $"SELECT * FROM backend.lifecycle_operations WHERE id = {id} FOR UPDATE").SingleOrDefaultAsync(ct);
        if (row == null || row.State is "completed" or "failed") return false;
        var now = await db.NowAsync(ct);
        var expired = row.DeadlineAt <= now;
        if (expired)
        {
            row.State = "failed";
            row.ErrorCode = "DEADLINE_EXCEEDED";
        }
        else if (participant == null)
        {
            if (row.State != "pending") return false;
            row.State = "processing";
        }
        else
        {
            var file = participant == LifecycleParticipant.File;
            if (row.State != "processing" || (file ? row.FileState : row.MlState) != "pending") return false;
            var result = completed == true ? "completed" : "failed";
            if (file) row.FileState = result;
            else row.MlState = result;
            if (result == "failed")
            {
                row.State = "failed";
                row.ErrorCode = file ? "FILE_FAILED" : "ML_FAILED";
            }
        }
        if (row.State == "processing" && row.FileState != "pending" && row.MlState != "pending")
        {
            if (beforeComplete == null || await beforeComplete(db, row, ct)) row.State = "completed";
            else
            {
                row.State = "failed";
                row.ErrorCode = "PURGE_BLOCKED";
            }
        }
        if (row.State is "completed" or "failed") row.FinishedAt = now;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return !expired;
    }
}
