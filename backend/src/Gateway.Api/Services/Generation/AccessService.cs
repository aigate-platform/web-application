using System.Text.Json.Serialization;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Generation;

public sealed record AccessInput(string Action, Scope Scope, Guid? ActorId = null, Guid? RequestId = null,
    Guid? ExecutionId = null, Guid? IncidentId = null, SourceRef[]? Sources = null, Guid? OwnerId = null,
    bool IncludeDeleted = false);
public sealed record SourceDecision(SourceRef Source, bool Allowed);
public sealed record AccessDecision(bool Allowed, SourceDecision[] Sources,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Scope? Scope = null);

public sealed class AccessService(IDbContextFactory<GatewayDbContext> factory)
{
    internal static async Task<SourceDecision[]> SourcesAsync(GatewayDbContext db, Scope scope,
        SourceRef[] sources, CancellationToken ct)
    {
        if (sources.Length == 0) return [];
        var ids = sources.Select(s => s.SourceId).Distinct().ToArray();
        var rows = await (from m in db.Messages join c in db.Chats on m.ChatId equals c.Id
            where ids.Contains(m.Id) && c.DeletedAt == null &&
                (scope.ProjectId != null ? c.ProjectId == scope.ProjectId : c.Id == scope.ChatId)
            select new { m.Id, m.Version, m.ChatId, c.ProjectId }).ToDictionaryAsync(m => m.Id, ct);
        var revoked = await db.FileAccessRevocations.Where(r => ids.Contains(r.FileId))
            .Select(r => new { r.FileId, r.ChatId }).ToArrayAsync(ct);
        var paths = sources.Where(s => s.ChatId.HasValue).Select(s => s.ChatId!.Value).Distinct().ToArray();
        var chats = await db.Chats.Where(c => paths.Contains(c.Id) && c.DeletedAt == null &&
            (scope.ProjectId != null ? c.ProjectId == scope.ProjectId : c.Id == scope.ChatId))
            .Select(c => c.Id).ToHashSetAsync(ct);
        // File Service verifies actual file links and versions. Backend checks the path and revocations.
        bool FileAllowed(SourceRef s)
        {
            if (string.IsNullOrWhiteSpace(s.Version) || s.SourceId == Guid.Empty || s.ProjectId != scope.ProjectId ||
                revoked.Any(r => r.FileId == s.SourceId && (r.ChatId == null || r.ChatId == s.ChatId))) return false;
            if (scope.Kind == "knowledge") return !s.ChatId.HasValue;
            return s.ChatId.HasValue && chats.Contains(s.ChatId.Value);
        }
        return sources.Select(s => new SourceDecision(s, s.Kind == "file" ? FileAllowed(s) : s.Kind == "message" && rows.TryGetValue(s.SourceId, out var m)
            && m.Version == s.Version && (s.ChatId is null || s.ChatId == m.ChatId)
            && (s.ProjectId is null || s.ProjectId == m.ProjectId))).ToArray();
    }

    public async Task<AccessDecision> CheckAsync(AccessInput input, CancellationToken ct)
    {
        if (input.Scope == null || input.Sources?.Any(s => s == null) == true)
            throw new BadHttpRequestException("Invalid access request.");
        var scope = input.Scope;
        var sources = input.Sources ?? [];
        AccessDecision Deny() => new(false, sources.Select(s => new SourceDecision(s, false)).ToArray());
        if (input.RequestId.HasValue != input.ExecutionId.HasValue ||
            (input.RequestId == null && input.ActorId == null)) throw new AccessDeniedException();
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var actor = input.ActorId;
        if (input.RequestId is { } id)
        {
            var (job, receipt) = await ExecutionService.CurrentAsync(db, id, input.ExecutionId!.Value, ct);
            if (actor.HasValue && actor != receipt.ActorId) throw new AccessDeniedException();
            actor = receipt.ActorId;
            if (scope.ChatId != null && scope.ChatId != job.ChatId) return Deny();
            scope = scope with { ChatId = job.ChatId };
        }
        var role = await db.Users.Where(u => u.Id == actor && u.BlockedAt == null && u.DeletedAt == null &&
            !u.MustChangePassword).Select(u => u.Role).SingleOrDefaultAsync(ct);
        if (role == null) return Deny();
        if (input.IncidentId.HasValue || input.IncludeDeleted || input.Action == "investigate" ||
            (role == "administrator" && input.OwnerId.HasValue && scope.ChatId.HasValue && actor != input.OwnerId))
        {
            // Investigation is strictly read-only and cannot be delegated to a generation.
            if (input.RequestId.HasValue || role is not ("administrator" or "moderator") ||
                input.Action is not ("read" or "download" or "investigate") ||
                (input.IncidentId == null && (role == "moderator" || input.Action == "investigate")) ||
                scope.ChatId == null || scope.Kind != (scope.ProjectId.HasValue ? "project" : "personal"))
                return Deny();
            var now = await db.NowAsync(ct);
            var room = await db.Chats.AsNoTracking().SingleOrDefaultAsync(c => c.Id == scope.ChatId &&
                c.ProjectId == scope.ProjectId && (c.DeletedAt == null || input.IncludeDeleted && c.PurgeAfter > now), ct);
            if (room is null || (input.OwnerId.HasValue && input.OwnerId != room.PersonalOwnerId) ||
                (role == "administrator" && room.PersonalOwnerId.HasValue && input.OwnerId != room.PersonalOwnerId))
                return Deny();
            if (input.IncidentId.HasValue && !await (from i in db.Incidents
                    join job in db.Requests on i.RequestId equals job.Id
                    where i.Id == input.IncidentId && i.ExpiresAt > now && job.ChatId == room.Id
                    select i.Id).AnyAsync(ct)) return Deny();
            var ids = sources.Select(s => s.SourceId).ToArray();
            var versions = await db.Messages.Where(m => m.ChatId == room.Id && ids.Contains(m.Id))
                .ToDictionaryAsync(m => m.Id, m => m.Version, ct);
            var files = await (from f in db.RequestFiles join job in db.Requests on f.RequestId equals job.Id
                where job.ChatId == room.Id && ids.Contains(f.FileId) select f.FileId).ToHashSetAsync(ct);
            var items = sources.Select(s => new SourceDecision(s, s.ChatId == room.Id && s.ProjectId == room.ProjectId &&
                (s.Kind == "message" && versions.TryGetValue(s.SourceId, out var version) && version == s.Version ||
                 s.Kind == "file" && files.Contains(s.SourceId)))).ToArray();
            // Record the authorization itself. Content readers audit the actual object they return.
            var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync(ct);
            db.AuditEvents.Add(new AuditEvent
            {
                ActorId = actor, ActorLabel = await db.Users.Where(u => u.Id == actor)
                    .Select(u => u.DisplayName).SingleAsync(ct),
                Action = "investigation.access", TargetKind = "chat", TargetId = room.Id.ToString(),
                CreatedAt = now, ExpiresAt = now.AddSeconds(ttl)
            });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(true, items, scope);
        }
        var write = input.Action is "write" or "upload" or "attach" or "dispatch" or "manage_file" or "manage_skill";
        var read = input.Action is "read" or "download" or "retrieve";
        if (scope.Kind == "knowledge")
        {
            if (scope.ProjectId != null || scope.ChatId != null || input.OwnerId != null ||
                !(read || role == "administrator" && input.Action == "manage_knowledge")) return Deny();
        }
        else
        {
            if ((!read && !write) || scope.Kind is not ("personal" or "project") ||
                (scope.Kind == "project") != scope.ProjectId.HasValue ||
                (input.Action == "dispatch" && !input.RequestId.HasValue)) return Deny();
            if (input.OwnerId.HasValue && actor != input.OwnerId)
            {
                if (role != "administrator" || input.RequestId.HasValue || scope.Kind != "personal" ||
                    input.Action is not ("read" or "download")) return Deny();
                actor = input.OwnerId;
            }
            if (scope.ChatId is { } chatId)
            {
                var access = await ChatAccessService.ResolveAsync(db, actor!.Value, chatId, ct);
                if (access is null || access.Chat.ProjectId != scope.ProjectId || write && !access.CanWrite) return Deny();
            }
            else if (scope.ProjectId is { } projectId)
            {
                if (!await db.Projects.AnyAsync(p => p.Id == projectId && p.DeletedAt == null &&
                    (p.OwnerId == actor || db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == actor &&
                        (!write || m.Role == "editor"))), ct)) return Deny();
            }
        }
        var decisions = await SourcesAsync(db, scope, sources, ct);
        return new(true, decisions, scope);
    }
}
