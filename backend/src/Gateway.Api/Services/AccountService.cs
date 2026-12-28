using System.Security.Cryptography;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Gateway.Api.Services;

internal enum AccountAction { Edit, Reset, Block, Unblock, Delete }
internal sealed record AccountChange(AccountProfile Profile, string? Password);

public sealed class AccountService(GatewayDbContext db, SessionRepository sessions,
    IPasswordHasher<User> hasher, TimeProvider clock)
{
    private static AccountProfile Profile(User u) => new(u.Id, u.Login ?? $"deleted-{u.Id:N}", u.DisplayName,
        u.Role, u.IsPrimaryAdmin, u.DeletedAt != null ? "deleted" : u.BlockedAt != null ? "blocked" : "active",
        u.MustChangePassword, u.CreatedAt, u.BlockedAt);

    private async Task<User> ActorAsync(CurrentUser actor, bool security, CancellationToken ct)
    {
        var user = await sessions.ProfileAsync(actor.UserId, actor.SessionId, clock.GetUtcNow().UtcDateTime, ct);
        if (user == null || user.User.MustChangePassword ||
            !(user.User.Role == "administrator" || security && user.User.Role == "moderator"))
            throw new AccessDeniedException();
        return user.User;
    }

    internal async Task<JournalPage<AccountProfile>> ListAsync(CurrentUser actor, string? q, string? role,
        string? status, Guid? cursor, int limit, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var administrator = await ActorAsync(actor, false, ct);
        var rows = db.Users.AsNoTracking();
        if (role != null)
        {
            if (role is not ("administrator" or "moderator" or "user")) throw new BadHttpRequestException("Role");
            rows = rows.Where(u => u.Role == role);
        }
        rows = status switch
        {
            null => rows,
            "active" => rows.Where(u => u.BlockedAt == null && u.DeletedAt == null),
            "blocked" => rows.Where(u => u.BlockedAt != null && u.DeletedAt == null),
            "deleted" => rows.Where(u => u.DeletedAt != null),
            _ => throw new BadHttpRequestException("Status")
        };
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = "%" + q.Trim().Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
            rows = rows.Where(u => EF.Functions.ILike(u.DisplayName, term, "!") ||
                u.Login != null && EF.Functions.ILike(u.Login, term, "!"));
        }
        if (cursor is Guid id)
        {
            if (!await rows.AnyAsync(u => u.Id == id, ct)) throw new BadHttpRequestException("Cursor");
            rows = rows.Where(u => u.Id.CompareTo(id) > 0);
        }
        var page = await rows.OrderBy(u => u.Id).Take(limit + 1).ToArrayAsync(ct);
        await AuditReadAsync(administrator, null, ct);
        await tx.CommitAsync(ct);
        return new(page.Take(limit).Select(Profile).ToArray(), page.Length > limit ? page[limit - 1].Id : null);
    }

    internal async Task<ServiceResult<AccountProfile>> GetAsync(CurrentUser actor, Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var administrator = await ActorAsync(actor, false, ct);
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user == null) return new ServiceResult<AccountProfile>.Failure(ServiceError.NotFound);
        await AuditReadAsync(administrator, id, ct);
        await tx.CommitAsync(ct);
        return new ServiceResult<AccountProfile>.Success(Profile(user));
    }

    private string IssuePassword(User user)
    {
        var secret = RandomNumberGenerator.GetString("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", 20);
        user.PasswordHash = hasher.HashPassword(user, secret);
        user.MustChangePassword = true;
        return secret;
    }

    private void Audit(User actor, string kind, Guid? target, string action, DateTime now, DateTime expires,
        string details = "{}") =>
        db.AuditEvents.Add(new AuditEvent { ActorId = actor.Id, ActorLabel = actor.DisplayName,
            TargetKind = kind, TargetId = target?.ToString() ?? "directory", Action = kind + "." + action,
            CreatedAt = now, ExpiresAt = expires, SafeDetails = details });

    // Keep filters and account contents out of the audit trail.
    private async Task AuditReadAsync(User actor, Guid? target, CancellationToken ct)
    {
        var now = await db.NowAsync(ct);
        var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync(ct);
        Audit(actor, "user", target, target == null ? "list" : "read", now, now.AddSeconds(ttl));
        await db.SaveChangesAsync(ct);
    }

    private async Task<bool> SaveAsync(User actor, Guid target, string action, DateTime now, CancellationToken ct)
    {
        var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync(ct);
        Audit(actor, "user", target, action, now, now.AddSeconds(ttl));
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "users_login_uq" }) { return false; }
    }

    internal async Task<ServiceResult<CreatedAccount>> CreateAsync(CurrentUser current, CreateAccountInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var actor = await ActorAsync(current, false, ct);
        var user = new User { Id = Guid.NewGuid(), Login = input.Login.Trim(), DisplayName = input.DisplayName.Trim(), Role = input.Role };
        var password = IssuePassword(user);
        db.Users.Add(user);
        if (!await SaveAsync(actor, user.Id, "create", await db.NowAsync(ct), ct))
            return new ServiceResult<CreatedAccount>.Failure(ServiceError.StateConflict);
        await tx.CommitAsync(ct);
        return new ServiceResult<CreatedAccount>.Success(new(Profile(user), password));
    }

    internal static bool Allowed(User actor, User target, AccountAction action)
    {
        if (target.Id == actor.Id || target.IsPrimaryAdmin) return false;
        if (actor.Role == "moderator")
            return target.Role == "user" && action is AccountAction.Block or AccountAction.Unblock;
        return actor.Role == "administrator" && (target.Role != "administrator" || actor.IsPrimaryAdmin);
    }

    internal async Task<ServiceResult<AccountChange>> ChangeAsync(CurrentUser current, Guid id,
        AccountAction action, PatchAccountInput? patch, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var actor = await ActorAsync(current, action is AccountAction.Block or AccountAction.Unblock, ct);
        var user = await db.Users.FromSql($"SELECT * FROM backend.users WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
        if (user == null || user.DeletedAt != null) return new ServiceResult<AccountChange>.Failure(ServiceError.NotFound);
        if (!Allowed(actor, user, action)) throw new AccessDeniedException();
        var now = await db.NowAsync(ct);
        string? password = null;
        var revoke = true;
        switch (action)
        {
            case AccountAction.Edit:
                revoke = patch!.Role != null && user.Role != patch.Role;
                user.Login = patch.Login?.Trim() ?? user.Login;
                user.DisplayName = patch.DisplayName?.Trim() ?? user.DisplayName;
                user.Role = patch.Role ?? user.Role;
                break;
            case AccountAction.Reset:
                password = IssuePassword(user);
                break;
            case AccountAction.Block:
                user.BlockedAt ??= now;
                break;
            case AccountAction.Unblock:
                revoke = false;
                user.BlockedAt = null;
                break;
            case AccountAction.Delete:
                await RemoveAccessAsync(id, actor, now, ct);
                user.Login = user.PasswordHash = null;
                user.DeletedAt = now;
                user.BlockedAt = null;
                break;
            default: throw new ArgumentOutOfRangeException(nameof(action));
        }
        user.UpdatedAt = now;
        if (revoke) await sessions.RevokeAsync(id, null, now, ct);
        if (!await SaveAsync(actor, id, action.ToString().ToLowerInvariant(), now, ct))
            return new ServiceResult<AccountChange>.Failure(ServiceError.StateConflict);
        await tx.CommitAsync(ct);
        return new ServiceResult<AccountChange>.Success(new(Profile(user), password));
    }

    private async Task RemoveAccessAsync(Guid id, User actor, DateTime now, CancellationToken ct)
    {
        var retention = await db.GatewaySettings.Select(s => new { s.ChatRetentionSeconds, s.AuditRetentionSeconds })
            .SingleAsync(ct);
        var due = now.AddSeconds(retention.ChatRetentionSeconds);
        var auditExpires = now.AddSeconds(retention.AuditRetentionSeconds);
        void Hide(Guid? chat, Guid? project)
        {
            var scope = new DeletionScope(chat, project, now, due);
            db.EnqueueLifecycle("hide", chat != null ? "chat" : "project", chat ?? project!.Value,
                now.AddMinutes(5), true, true, JsonSerializer.Serialize(scope, LifecycleService.Wire));
        }
        void DeleteChat(Chat chat)
        {
            chat.DeletedAt = now;
            chat.DeletedBy = actor.Id;
            chat.PurgeAfter = due;
            Audit(actor, "chat", chat.Id, "delete", now, auditExpires);
        }
        foreach (var chat in await db.Chats.Where(c => c.PersonalOwnerId == id && c.DeletedAt == null).ToListAsync(ct))
        {
            DeleteChat(chat);
            Hide(chat.Id, null);
        }
        db.EnqueueLifecycle("purge", "personal_user", id, now.AddMinutes(5), true, false);
        await db.ProjectMembers.Where(m => m.UserId == id).ExecuteDeleteAsync(ct);
        await db.Invitations.Where(i => i.CreatedBy == id && i.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, now), ct);
        foreach (var project in await db.Projects.Where(p => p.OwnerId == id && p.DeletedAt == null).ToListAsync(ct))
        {
            var candidates = await (from m in db.ProjectMembers join u in db.Users on m.UserId equals u.Id
                where m.ProjectId == project.Id && u.DeletedAt == null && u.BlockedAt == null select m).ToListAsync(ct);
            project.UpdatedAt = now;
            if (candidates.Count != 0)
            {
                var editors = candidates.Where(m => m.Role == "editor").ToList();
                var pool = editors.Count == 0 ? candidates : editors;
                var next = pool[RandomNumberGenerator.GetInt32(pool.Count)];
                db.ProjectMembers.Remove(next);
                project.OwnerId = next.UserId;
                Audit(actor, "project", project.Id, "owner_changed", now, auditExpires,
                    JsonSerializer.Serialize(new { previous_owner_id = id, new_owner_id = next.UserId }));
                continue;
            }
            project.DeletedAt = now;
            project.DeletedBy = actor.Id;
            Audit(actor, "project", project.Id, "delete", now, auditExpires);
            // Audit each newly hidden chat, but send a single lifecycle command for the entire project.
            foreach (var chat in await db.Chats.Where(c => c.ProjectId == project.Id && c.DeletedAt == null).ToListAsync(ct))
                DeleteChat(chat);
            Hide(null, project.Id);
        }
    }
}
