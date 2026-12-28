using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Projects;

public sealed class IssuedInvitation(Guid id, string token, DateTime expiresAt)
{
    public Guid Id { get; } = id;
    public string Token { get; } = token;
    public DateTime ExpiresAt { get; } = expiresAt;
}

public sealed class InvitationService(IDbContextFactory<GatewayDbContext> factory, TimeProvider clock)
{
    private static byte[] Digest(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    // Recheck the session under the same gate as password resets, account deletion and project changes.
    private async Task<User?> ActorAsync(GatewayDbContext db, CurrentUser actor, CancellationToken ct)
    {
        await db.LockAccessAsync(ct);
        var profile = await new SessionRepository(db).ProfileAsync(actor.UserId, actor.SessionId,
            clock.GetUtcNow().UtcDateTime, ct);
        return profile?.User is { MustChangePassword: false } user ? user : null;
    }

    private async Task<User?> OwnerAsync(GatewayDbContext db, CurrentUser actor, Guid project, CancellationToken ct)
    {
        var user = await ActorAsync(db, actor, ct);
        return user != null && await db.Projects.AnyAsync(
            p => p.Id == project && p.OwnerId == user.Id && p.DeletedAt == null, ct) ? user : null;
    }

    private static async Task AuditAsync(GatewayDbContext db, User actor, string action, Guid invitation,
        Guid project, string role, DateTime now, CancellationToken ct)
    {
        var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync(ct);
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = actor.Id, ActorLabel = actor.DisplayName, Action = action, TargetKind = "invitation",
            TargetId = invitation.ToString(), CreatedAt = now, ExpiresAt = now.AddSeconds(ttl),
            SafeDetails = JsonSerializer.Serialize(new { project_id = project, role })
        });
    }

    internal async Task<JournalPage<InvitationView>?> ListAsync(CurrentUser actor, Guid project, Guid? cursor,
        int limit, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await OwnerAsync(db, actor, project, ct) == null) return null;
        var rows = db.Invitations.AsNoTracking().Where(i => i.ProjectId == project);
        if (cursor is Guid id)
        {
            var time = await rows.Where(i => i.Id == id).Select(i => (DateTime?)i.CreatedAt)
                .SingleOrDefaultAsync(ct) ?? throw new BadHttpRequestException("Invalid invitation cursor.");
            rows = rows.Where(i => i.CreatedAt < time || i.CreatedAt == time && i.Id.CompareTo(id) > 0);
        }
        var page = await rows.OrderByDescending(i => i.CreatedAt).ThenBy(i => i.Id)
            .Select(i => new InvitationView(i.Id, i.ProjectId, i.Role, i.ExpiresAt, i.RevokedAt))
            .Take(limit + 1).ToArrayAsync(ct);
        await tx.CommitAsync(ct);
        return page.Length > limit ? new(page[..limit], page[limit - 1].InviteId) : new(page, null);
    }

    public async Task<IssuedInvitation?> IssueAsync(CurrentUser actor, Guid project, string role, int ttlSeconds,
        CancellationToken ct)
    {
        if (role is not ("editor" or "viewer")) throw new ArgumentOutOfRangeException(nameof(role));
        if (ttlSeconds is not (3600 or 86400 or 604800)) throw new ArgumentOutOfRangeException(nameof(ttlSeconds));
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var owner = await OwnerAsync(db, actor, project, ct);
        if (owner == null) return null;
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var now = await db.NowAsync(ct);
        var link = new Invitation { Id = Guid.NewGuid(), ProjectId = project, CreatedBy = owner.Id, Role = role,
            TokenDigest = Digest(token), CreatedAt = now, ExpiresAt = now.AddSeconds(ttlSeconds) };
        db.Invitations.Add(link);
        await AuditAsync(db, owner, "invitation.create", link.Id, project, role, now, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(link.Id, token, link.ExpiresAt);
    }

    public async Task<ServiceResult<bool>> RevokeAsync(CurrentUser actor, Guid project, Guid invitation, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var owner = await OwnerAsync(db, actor, project, ct);
        if (owner == null) return new ServiceResult<bool>.Failure(ServiceError.Forbidden);
        var link = await db.Invitations.SingleOrDefaultAsync(i => i.Id == invitation && i.ProjectId == project, ct);
        if (link == null) return new ServiceResult<bool>.Failure(ServiceError.NotFound);
        if (link.RevokedAt != null) return new ServiceResult<bool>.Success(false);
        var now = await db.NowAsync(ct);
        link.RevokedAt = now;
        await AuditAsync(db, owner, "invitation.revoke", invitation, project, link.Role, now, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new ServiceResult<bool>.Success(true);
    }

    public async Task<ServiceResult<MembershipResult>> AcceptAsync(CurrentUser actor, string token, CancellationToken ct)
    {
        if (token is not { Length: 43 }) return new ServiceResult<MembershipResult>.Failure(ServiceError.NotFound);
        var digest = Digest(token);
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var user = await ActorAsync(db, actor, ct);
        if (user == null) return new ServiceResult<MembershipResult>.Failure(ServiceError.Forbidden);
        var link = await (from i in db.Invitations join p in db.Projects on i.ProjectId equals p.Id
            where i.TokenDigest == digest && p.DeletedAt == null
            select new { i.Id, i.ProjectId, i.Role, i.ExpiresAt, i.RevokedAt, p.OwnerId, p.Title, p.CreatedAt })
            .SingleOrDefaultAsync(ct);
        if (link == null) return new ServiceResult<MembershipResult>.Failure(ServiceError.NotFound);
        var now = await db.NowAsync(ct);
        if (link.RevokedAt != null || link.ExpiresAt <= now)
            return new ServiceResult<MembershipResult>.Failure(ServiceError.InvitationExpired);
        var current = link.OwnerId == user.Id ? "owner" : await db.ProjectMembers
            .Where(m => m.ProjectId == link.ProjectId && m.UserId == user.Id)
            .Select(m => m.Role).SingleOrDefaultAsync(ct);
        if (current == null)
        {
            db.ProjectMembers.Add(new ProjectMember
                { ProjectId = link.ProjectId, UserId = user.Id, Role = link.Role, JoinedAt = now });
            await AuditAsync(db, user, "invitation.accept", link.Id, link.ProjectId, link.Role, now, ct);
            await db.SaveChangesAsync(ct);
        }
        var card = new ProjectCard(link.ProjectId, link.Title, current ?? link.Role, link.OwnerId, link.CreatedAt);
        await tx.CommitAsync(ct);
        return new ServiceResult<MembershipResult>.Success(new(card, current != null));
    }
}
