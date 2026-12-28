using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.DataAccess.Repositories;

public sealed class UserRepository(GatewayDbContext db)
{
    public Task<User?> FindAsync(string login, CancellationToken ct) =>
        db.Users.FromSqlInterpolated($"SELECT * FROM backend.users WHERE lower(login) = lower({login}) AND deleted_at IS NULL")
            .AsNoTracking().SingleOrDefaultAsync(ct);

    // Serialize password changes and session issuance against account updates.
    public Task<User?> LockActiveAsync(Guid id, CancellationToken ct) =>
        db.Users.FromSqlInterpolated($"SELECT * FROM backend.users WHERE id = {id} AND blocked_at IS NULL AND deleted_at IS NULL FOR UPDATE")
            .SingleOrDefaultAsync(ct);
}
