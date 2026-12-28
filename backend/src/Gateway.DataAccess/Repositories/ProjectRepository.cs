using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.DataAccess.Repositories;

public sealed class ProjectRepository(GatewayDbContext db)
{
    // The owner exists only on projects. An owner never needs a project_members row.
    public IQueryable<Project> Visible(Guid actor) => db.Projects.Where(p => p.DeletedAt == null &&
        (p.OwnerId == actor || db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == actor)));

    public IQueryable<User> Members(Guid projectId, Guid ownerId) =>
        db.Users.AsNoTracking().Where(u => u.DeletedAt == null &&
            (u.Id == ownerId || db.ProjectMembers.Any(m => m.ProjectId == projectId && m.UserId == u.Id)));

    public Task<ProjectMember?> MembershipAsync(Guid projectId, Guid userId, CancellationToken ct) =>
        db.ProjectMembers.SingleOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == userId, ct);
}
