using System.Text.Json;
using System.Text.Json.Serialization;
using Gateway.Api.Auth;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Generation;

public sealed record Deleted(Guid Id, DateTime DeletedAt, DateTime PurgeAfter);
internal sealed record DeletionScope(Guid? ChatId, Guid? ProjectId, DateTime DeletedAt, DateTime PurgeAfter,
    Guid? ActorId = null);
internal sealed record LifecycleCommand(Guid OperationId, string Action, string TargetKind, Guid TargetId,
    Guid? ChatId, Guid? ProjectId, DateTime DeletedAt, DateTime PurgeAfter,
    [property: JsonIgnore] Guid? ActorId = null);
internal sealed record LifecycleReceipt(Guid OperationId, bool Completed, Guid[]? RetainedFileIds = null);
internal interface ILifecycleClient
{
    Task<LifecycleReceipt?> SendAsync(LifecycleParticipant service, LifecycleCommand command, CancellationToken ct);
}

public sealed class LifecycleService(IDbContextFactory<GatewayDbContext> factory, TimeProvider clock)
{
    internal static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<Deleted> HideAsync(CurrentUser user, Guid id, bool project, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var actor = user.UserId;
        var session = await new SessionRepository(db).ProfileAsync(actor, user.SessionId, clock.GetUtcNow().UtcDateTime, ct);
        if (session == null || session.User.MustChangePassword) throw new AccessDeniedException();
        var settings = await db.GatewaySettings.SingleAsync(ct);
        var now = await db.NowAsync(ct);
        var due = now.AddSeconds(settings.ChatRetentionSeconds);
        var label = session.User.DisplayName;
        Guid? projectId;
        if (project)
        {
            var row = await db.Projects.SingleOrDefaultAsync(p => p.Id == id && p.OwnerId == actor &&
                p.DeletedAt == null, ct) ?? throw new AccessDeniedException();
            projectId = id;
            row.DeletedAt = now;
            row.DeletedBy = actor;
            var chats = db.Chats.Where(c => c.ProjectId == id);
            var visible = chats.Where(c => c.DeletedAt == null);
            foreach (var chatId in await visible.Select(c => c.Id).ToArrayAsync(ct))
                db.AuditEvents.Add(new AuditEvent { ActorId = actor, ActorLabel = label, Action = "chat.delete",
                    TargetKind = "chat", TargetId = chatId.ToString(), CreatedAt = now,
                    ExpiresAt = now.AddSeconds(settings.AuditRetentionSeconds) });
            await visible.ExecuteUpdateAsync(set => set
                .SetProperty(c => c.DeletedAt, now).SetProperty(c => c.DeletedBy, actor)
                .SetProperty(c => c.PurgeAfter, due), ct);
            if (await chats.MaxAsync(c => c.PurgeAfter, ct) is DateTime last && last > due) due = last;
        }
        else
        {
            var access = await ChatAccessService.ResolveAsync(db, actor, id, ct);
            if (access is not { CanWrite: true }) throw new AccessDeniedException();
            projectId = access.Chat.ProjectId;
            access.Chat.DeletedAt = now;
            access.Chat.DeletedBy = actor;
            access.Chat.PurgeAfter = due;
        }
        var kind = project ? "project" : "chat";
        var scope = new DeletionScope(project ? null : id, projectId, now, due);
        db.EnqueueLifecycle("hide", kind, id, now.AddMinutes(5), true, true, JsonSerializer.Serialize(scope, Wire));
        db.AuditEvents.Add(new AuditEvent { ActorId = actor, ActorLabel = label, Action = kind + ".delete",
            TargetKind = kind, TargetId = id.ToString(), CreatedAt = now, ExpiresAt = now.AddSeconds(settings.AuditRetentionSeconds) });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(id, now, due);
    }

    private static IQueryable<Chat> Rooms(GatewayDbContext db, LifecycleOperation op) =>
        op.TargetKind == "chat" ? db.Chats.Where(c => c.Id == op.TargetId) : db.Chats.Where(c => c.ProjectId == op.TargetId);

    private static async Task<bool> CanPurgeAsync(GatewayDbContext db, LifecycleOperation op, DateTime now, CancellationToken ct)
    {
        var rooms = Rooms(db, op);
        if (op.TargetKind == "project")
        {
            if (!await db.Projects.AnyAsync(p => p.Id == op.TargetId && p.DeletedAt != null, ct)) return false;
        }
        else if (op.TargetKind != "chat" || !await rooms.AnyAsync(ct)) return false;
        if (await rooms.AnyAsync(c => c.DeletedAt == null || c.PurgeAfter == null || c.PurgeAfter > now, ct)) return false;
        return !await db.Requests.AnyAsync(r => rooms.Any(c => c.Id == r.ChatId) &&
            (r.Status == "queued" || r.Status == "processing"), ct);
    }

    internal async Task ScheduleAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var now = await db.NowAsync(ct);
        // Schedule at most one purge per hidden target, including after a failed attempt.
        var due = await db.LifecycleOperations.FromSql($"""
            SELECT * FROM backend.lifecycle_operations h
            WHERE h.action='hide' AND h.state='completed' AND h.target_kind IN ('chat','project','file')
              AND (h.target_scope->>'purge_after')::timestamptz <= {now}
              AND NOT EXISTS (SELECT 1 FROM backend.lifecycle_operations p
                WHERE p.target_id=h.target_id AND p.target_kind=h.target_kind AND p.action='purge')
              AND (h.target_kind IN ('project','file') OR EXISTS (SELECT 1 FROM backend.chats c WHERE c.id=h.target_id))
              AND NOT EXISTS (SELECT 1 FROM backend.requests r JOIN backend.chats c ON c.id=r.chat_id
                WHERE r.status IN ('queued','processing') AND
                  ((h.target_kind='chat' AND c.id=h.target_id) OR (h.target_kind='project' AND c.project_id=h.target_id)
                   OR (h.target_kind='file' AND (
                       EXISTS (SELECT 1 FROM backend.request_files f WHERE f.request_id=r.id AND f.file_id=h.target_id)
                       OR EXISTS (SELECT 1 FROM backend.request_sources s WHERE s.request_id=r.id
                                  AND s.source_kind='file' AND s.source_id=h.target_id)))))
            ORDER BY h.created_at LIMIT 10
            """).ToListAsync(ct);
        foreach (var op in due)
        {
            if (op.TargetKind == "file")
            {
                if (!await db.FileAccessRevocations.AnyAsync(v => v.FileId == op.TargetId && v.ChatId == null, ct))
                    continue;
            }
            else if (!await CanPurgeAsync(db, op, now, ct)) continue;
            // Do not race a project-wide purge against a pending purge of one of its rooms.
            if (op.TargetKind == "project" && (due.Any(other => other.TargetKind == "chat" &&
                    JsonSerializer.Deserialize<DeletionScope>(other.TargetScope, Wire)?.ProjectId == op.TargetId) ||
                await db.LifecycleOperations.AnyAsync(x => x.TargetKind == "chat" &&
                    (x.State == "pending" || x.State == "processing") && db.Chats.Any(c =>
                        c.ProjectId == op.TargetId && c.Id == x.TargetId), ct))) continue;
            db.EnqueueLifecycle("purge", op.TargetKind, op.TargetId, now.AddMinutes(5), true, true, op.TargetScope);
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    internal static async Task<Guid[]> SharedFilesAsync(GatewayDbContext db, LifecycleOperation op, CancellationToken ct)
    {
        // F03 retains a file through another live room in the same project only. RequestFiles
        // is written before F01, so a failed binding is not evidence of a shared link.
        if (op.TargetKind != "chat") return [];
        var links = from f in db.RequestFiles
                    join r in db.Requests on f.RequestId equals r.Id
                    join c in db.Chats on r.ChatId equals c.Id
                    where c.ProjectId != null && r.ErrorCode != "FILE_BIND_FAILED" &&
                        !db.FileAccessRevocations.Any(v => v.FileId == f.FileId && (v.ChatId == null || v.ChatId == c.Id))
                    select new { f.FileId, c.Id, c.ProjectId, c.DeletedAt };
        var origin = links.Where(l => l.Id == op.TargetId).Select(l => new { l.ProjectId, l.FileId });
        var active = links.Where(l => l.Id != op.TargetId && l.DeletedAt == null)
            .Select(l => new { l.ProjectId, l.FileId });
        return await origin.Intersect(active).Select(l => l.FileId).ToArrayAsync(ct);
    }

    // Final ACK and local cascade share a transaction. An interrupted purge cannot be reported as completed.
    internal static async Task<bool> RemoveAsync(GatewayDbContext db, LifecycleOperation op, CancellationToken ct)
    {
        if (!await CanPurgeAsync(db, op, await db.NowAsync(ct), ct)) return false;
        await Rooms(db, op).ExecuteDeleteAsync(ct);
        if (op.TargetKind == "project") await db.Projects.Where(p => p.Id == op.TargetId).ExecuteDeleteAsync(ct);
        return true;
    }
}
