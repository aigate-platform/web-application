using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Projects;

public sealed class ProjectService(GatewayDbContext db, ProjectRepository projects,
    SessionRepository sessions, CurrentUser actor, TimeProvider clock)
{
    // Permission changes, acceptance of invitations and generation dispatch use the same gate.
    private async Task<string> AuthorizeAsync(CancellationToken ct)
    {
        await db.LockAccessAsync(ct);
        var session = await sessions.ProfileAsync(actor.UserId, actor.SessionId, clock.GetUtcNow().UtcDateTime, ct);
        if (session == null || session.User.MustChangePassword) throw new AccessDeniedException();
        return session.User.DisplayName;
    }

    private async Task SaveAsync(string label, Guid project, string action, object details, CancellationToken ct)
    {
        var now = await db.NowAsync(ct);
        var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync(ct);
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = actor.UserId, ActorLabel = label, TargetKind = "project", TargetId = project.ToString(),
            Action = action, CreatedAt = now, ExpiresAt = now.AddSeconds(ttl),
            SafeDetails = JsonSerializer.Serialize(details)
        });
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<ProjectCard> Cards(IQueryable<Project> rows) =>
        rows.Select(p => new ProjectCard(p.Id, p.Title, p.OwnerId == actor.UserId ? "owner" :
            db.ProjectMembers.Where(m => m.ProjectId == p.Id && m.UserId == actor.UserId)
                .Select(m => m.Role).First(), p.OwnerId, p.CreatedAt));

    public async Task<JournalPage<ProjectCard>> ListAsync(Guid? cursor, int limit, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AuthorizeAsync(ct);
        var rows = projects.Visible(actor.UserId);
        if (cursor is Guid id)
        {
            var created = await rows.Where(p => p.Id == id).Select(p => (DateTime?)p.CreatedAt)
                .SingleOrDefaultAsync(ct) ?? throw new BadHttpRequestException("Invalid cursor.");
            rows = rows.Where(p => p.CreatedAt < created || p.CreatedAt == created && p.Id.CompareTo(id) > 0);
        }
        var page = await Cards(rows.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id))
            .Take(limit + 1).ToArrayAsync(ct);
        return page.Length > limit ? new(page[..limit], page[limit - 1].ProjectId) : new(page, null);
    }

    public async Task<ProjectCard> GetAsync(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AuthorizeAsync(ct);
        return await Cards(projects.Visible(actor.UserId).Where(p => p.Id == id))
            .SingleOrDefaultAsync(ct) ?? throw new ResourceNotFoundException();
    }

    public async Task<ProjectCard> CreateAsync(string title, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var label = await AuthorizeAsync(ct);
        var now = await db.NowAsync(ct);
        var project = new Project { Id = Guid.NewGuid(), OwnerId = actor.UserId, Title = title.Trim(),
            CreatedAt = now, UpdatedAt = now };
        db.Projects.Add(project);
        await SaveAsync(label, project.Id, "project.create", new { }, ct);
        await tx.CommitAsync(ct);
        return new(project.Id, project.Title, "owner", project.OwnerId, project.CreatedAt);
    }

    public async Task<ProjectCard> RenameAsync(Guid id, string title, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var label = await AuthorizeAsync(ct);
        var project = await projects.Visible(actor.UserId).SingleOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new AccessDeniedException();
        var owner = project.OwnerId == actor.UserId;
        if (!owner && (await projects.MembershipAsync(id, actor.UserId, ct))?.Role != "editor")
            throw new AccessDeniedException();
        project.Title = title.Trim();
        project.UpdatedAt = await db.NowAsync(ct);
        await SaveAsync(label, id, "project.rename", new { }, ct);
        await tx.CommitAsync(ct);
        return new(id, project.Title, owner ? "owner" : "editor", project.OwnerId, project.CreatedAt);
    }

    public async Task<JournalPage<MemberCard>> ListMembersAsync(Guid id, Guid? cursor, int limit, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await AuthorizeAsync(ct);
        var ownerId = await projects.Visible(actor.UserId).Where(p => p.Id == id).Select(p => (Guid?)p.OwnerId)
            .SingleOrDefaultAsync(ct) ?? throw new ResourceNotFoundException();
        var rows = projects.Members(id, ownerId);
        if (cursor is Guid userId)
        {
            if (!await rows.AnyAsync(u => u.Id == userId, ct)) throw new BadHttpRequestException("Invalid cursor.");
            rows = rows.Where(u => u.Id.CompareTo(userId) > 0);
        }
        var page = await rows.OrderBy(u => u.Id).Take(limit + 1)
            .Select(u => new MemberCard(u.Id, u.DisplayName, u.Id == ownerId ? "owner" :
                db.ProjectMembers.Where(m => m.ProjectId == id && m.UserId == u.Id).Select(m => m.Role).First()))
            .ToArrayAsync(ct);
        return page.Length > limit ? new(page[..limit], page[limit - 1].UserId) : new(page, null);
    }

    private async Task<ProjectMember> ManagedMemberAsync(Guid id, Guid userId, CancellationToken ct)
    {
        if (actor.UserId == userId || !await db.Projects.AnyAsync(
                p => p.Id == id && p.OwnerId == actor.UserId && p.DeletedAt == null, ct))
            throw new AccessDeniedException();
        return await projects.MembershipAsync(id, userId, ct) ?? throw new ResourceNotFoundException();
    }

    public async Task<MemberCard> ChangeRoleAsync(Guid id, Guid userId, string role, CancellationToken ct)
    {
        if (role is not ("editor" or "viewer")) throw new BadHttpRequestException("Invalid role.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var label = await AuthorizeAsync(ct);
        var member = await ManagedMemberAsync(id, userId, ct);
        var name = await db.Users.Where(u => u.Id == userId && u.DeletedAt == null)
            .Select(u => u.DisplayName).SingleOrDefaultAsync(ct) ?? throw new ResourceNotFoundException();
        if (member.Role != role)
        {
            var previous = member.Role;
            member.Role = role;
            await SaveAsync(label, id, "project.member_role", new { user_id = userId, previous, role }, ct);
        }
        await tx.CommitAsync(ct);
        return new(userId, name, role);
    }

    public async Task RemoveAsync(Guid id, Guid userId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var label = await AuthorizeAsync(ct);
        var member = await ManagedMemberAsync(id, userId, ct);
        // All project access checks resolve live membership. Already dispatched jobs keep their original sender.
        db.ProjectMembers.Remove(member);
        await SaveAsync(label, id, "project.member_removed", new { user_id = userId, role = member.Role }, ct);
        await tx.CommitAsync(ct);
    }
}
