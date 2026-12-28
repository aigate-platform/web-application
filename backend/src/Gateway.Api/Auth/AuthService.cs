using Gateway.Api.Contracts;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Auth;

public sealed class AuthService(GatewayDbContext db, UserRepository users, SessionRepository sessions,
    SessionTokens tokens, IPasswordHasher<User> hasher, TimeProvider clock)
{
    internal sealed record Issued(SessionResponse Body, string Cookie);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private SessionResponse Profile(User user, string token, DateTime expires) =>
        new(new AccountProfile(user.Id, user.Login!, user.DisplayName, user.Role, user.IsPrimaryAdmin,
            "active", user.MustChangePassword, user.CreatedAt, user.BlockedAt), tokens.CsrfToken(token), expires);

    internal async Task<Issued?> LoginAsync(LoginInput input, CancellationToken ct)
    {
        var candidate = await users.FindAsync(input.Login, ct);
        if (candidate?.PasswordHash is not { } hash || candidate.BlockedAt != null)
        {
            // Keep the cost of an unknown or blocked login comparable to a failed password.
            ArgonPasswordHasher.Create(input.Password);
            return null;
        }
        if (hasher.VerifyHashedPassword(candidate, hash, input.Password) == PasswordVerificationResult.Failed)
            return null;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var user = await users.LockActiveAsync(candidate.Id, ct);
        if (user == null || user.PasswordHash != hash || user.Login != candidate.Login) return null;
        var issued = await IssueAsync(user, "auth.login", ct);
        await tx.CommitAsync(ct);
        return issued;
    }

    internal async Task<SessionResponse?> MeAsync(CurrentUser actor, string cookie, CancellationToken ct)
    {
        var session = await sessions.ProfileAsync(actor.UserId, actor.SessionId, Now, ct);
        return session == null ? null : Profile(session.User, cookie, session.ExpiresAt);
    }

    internal async Task<Issued?> ChangeAsync(CurrentUser actor, PasswordChangeInput input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var user = await users.LockActiveAsync(actor.UserId, ct);
        if (user?.PasswordHash is not { } hash ||
            await sessions.ProfileAsync(actor.UserId, actor.SessionId, Now, ct) == null ||
            hasher.VerifyHashedPassword(user, hash, input.CurrentPassword) == PasswordVerificationResult.Failed)
            return null;

        user.PasswordHash = hasher.HashPassword(user, input.NewPassword);
        user.MustChangePassword = false;
        user.UpdatedAt = Now;
        await sessions.RevokeAsync(user.Id, null, Now, ct);
        var issued = await IssueAsync(user, "auth.password", ct);
        await tx.CommitAsync(ct);
        return issued;
    }

    internal async Task LogoutAsync(CurrentUser actor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var user = await users.LockActiveAsync(actor.UserId, ct);
        if (user != null && await sessions.RevokeAsync(actor.UserId, actor.SessionId, Now, ct) == 1)
        {
            await AuditAsync(user, "auth.logout", ct);
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
    }

    private async Task<Issued> IssueAsync(User user, string action, CancellationToken ct)
    {
        var session = tokens.Create(user.Id, out var cookie);
        db.Sessions.Add(session);
        await AuditAsync(user, action, ct);
        await db.SaveChangesAsync(ct);
        return new Issued(Profile(user, cookie, session.ExpiresAt), cookie);
    }

    private async Task AuditAsync(User user, string action, CancellationToken ct)
    {
        var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync(ct);
        var now = Now;
        db.AuditEvents.Add(new AuditEvent { ActorId = user.Id, ActorLabel = user.DisplayName, Action = action,
            TargetKind = "user", TargetId = user.Id.ToString(), CreatedAt = now, ExpiresAt = now.AddSeconds(ttl) });
    }
}
