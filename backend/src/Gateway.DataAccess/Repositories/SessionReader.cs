using Gateway.DataAccess.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Gateway.DataAccess.Repositories;

public sealed record SessionIdentity(Guid SessionId, Guid UserId, string Role, bool IsPrimaryAdmin,
    bool MustChangePassword, DateTime CreatedAt, DateTime ExpiresAt, byte[] CsrfDigest);

public sealed class SessionReader(GatewayDbContext database)
{
    public Task<SessionIdentity?> FindAsync(byte[] digest, CancellationToken cancellationToken) =>
        database.Sessions.AsNoTracking()
            .Where(s => s.TokenDigest == digest && s.RevokedAt == null &&
                        s.User.BlockedAt == null && s.User.DeletedAt == null)
            .Select(s => new SessionIdentity(s.Id, s.UserId, s.User.Role, s.User.IsPrimaryAdmin,
                s.User.MustChangePassword, s.CreatedAt, s.ExpiresAt, s.CsrfDigest))
            .SingleOrDefaultAsync(cancellationToken);
}
