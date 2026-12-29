using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.DataAccess.Repositories;

public sealed class SessionRepository(GatewayDbContext db)
{
    private IQueryable<Session> Active(Guid userId, DateTime now) =>
        db.Sessions.Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now && s.CreatedAt <= now);

    public Task<Session?> ProfileAsync(Guid userId, Guid sessionId, DateTime now, CancellationToken ct) =>
        Active(userId, now).AsNoTracking().Where(s => s.Id == sessionId && s.User.BlockedAt == null && s.User.DeletedAt == null)
            .Include(s => s.User).SingleOrDefaultAsync(ct);

    public Task<int> RevokeAsync(Guid userId, Guid? sessionId, DateTime now, CancellationToken ct)
    {
        // A session issued by a slightly faster API clock must not survive a password change.
        var query = db.Sessions.Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now);
        if (sessionId is Guid id) query = query.Where(s => s.Id == id);
        return query.ExecuteUpdateAsync(update => update.SetProperty(s => s.RevokedAt, now), ct);
    }
}
