using System.Security.Cryptography;
using System.Text;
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

public sealed record Membership(Guid ProjectId, string Role, bool AlreadyMember);

public sealed class InvitationService(IDbContextFactory<GatewayDbContext> factory)
{
    private static byte[] Digest(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static Task<bool> ActiveAsync(GatewayDbContext db, Guid id, CancellationToken ct) =>
        db.Users.AnyAsync(u => u.Id == id && u.BlockedAt == null && u.DeletedAt == null && !u.MustChangePassword, ct);

    private static async Task<bool> OwnsAsync(GatewayDbContext db, Guid actor, Guid project, CancellationToken ct) =>
        await ActiveAsync(db, actor, ct) && await db.Projects.AnyAsync(
            p => p.Id == project && p.OwnerId == actor && p.DeletedAt == null, ct);

    public async Task<IssuedInvitation?> IssueAsync(Guid actor, Guid project, string role, int ttlSeconds,
        CancellationToken ct)
    {
        if (role is not ("editor" or "viewer")) throw new ArgumentOutOfRangeException(nameof(role));
        if (ttlSeconds is not (3600 or 86400 or 604800)) throw new ArgumentOutOfRangeException(nameof(ttlSeconds));
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        if (!await OwnsAsync(db, actor, project, ct)) return null;
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var now = await db.NowAsync(ct);
        var link = new Invitation { ProjectId = project, CreatedBy = actor, Role = role, TokenDigest = Digest(token),
            CreatedAt = now, ExpiresAt = now.AddSeconds(ttlSeconds) };
        db.Invitations.Add(link);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(link.Id, token, link.ExpiresAt);
    }

    public async Task<bool> RevokeAsync(Guid actor, Guid project, Guid invitation, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        if (!await OwnsAsync(db, actor, project, ct)) return false;
        var link = await db.Invitations.SingleOrDefaultAsync(i => i.Id == invitation && i.ProjectId == project, ct);
        if (link == null) return false;
        link.RevokedAt ??= await db.NowAsync(ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<Membership?> AcceptAsync(Guid actor, string token, CancellationToken ct)
    {
        if (token is not { Length: 43 }) return null;
        var digest = Digest(token);
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        if (!await ActiveAsync(db, actor, ct)) return null;
        var link = await (from i in db.Invitations join p in db.Projects on i.ProjectId equals p.Id
            where i.TokenDigest == digest && i.RevokedAt == null && p.DeletedAt == null
            select new { i.ProjectId, i.Role, i.ExpiresAt, p.OwnerId }).SingleOrDefaultAsync(ct);
        if (link == null || link.ExpiresAt <= await db.NowAsync(ct)) return null;
        var role = link.OwnerId == actor ? "owner" : await db.ProjectMembers
            .Where(m => m.ProjectId == link.ProjectId && m.UserId == actor)
            .Select(m => m.Role).SingleOrDefaultAsync(ct);
        if (role != null) return new(link.ProjectId, role, true);
        db.ProjectMembers.Add(new ProjectMember { ProjectId = link.ProjectId, UserId = actor, Role = link.Role });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(link.ProjectId, link.Role, false);
    }
}
