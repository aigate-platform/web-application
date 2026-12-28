using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.DataAccess.Repositories;

public sealed class ChatRepository(GatewayDbContext db)
{
    public IQueryable<Chat> Visible(Guid actor, Guid? project, bool search)
    {
        var rows = db.Chats.AsNoTracking().Where(c => c.DeletedAt == null);
        if (project == null && !search) return rows.Where(c => c.PersonalOwnerId == actor);
        if (project != null) rows = rows.Where(c => c.ProjectId == project);
        return rows.Where(c => c.PersonalOwnerId == actor || db.Projects.Any(p =>
            p.Id == c.ProjectId && p.DeletedAt == null && (p.OwnerId == actor ||
            db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == actor))));
    }

    public IQueryable<Message> Published => db.Messages.AsNoTracking().Where(m =>
        m.Role == "user" || (m.Role == "assistant" &&
            db.Requests.Any(r => r.Id == m.RequestId && r.Status == "completed")));

    public IQueryable<Chat> Search(Guid actor, Guid? project, string pattern)
    {
        var published = Published;
        return Visible(actor, project, true).Where(c => EF.Functions.ILike(c.Title, pattern, "!") ||
            published.Any(m => m.ChatId == c.Id && EF.Functions.ILike(m.Text, pattern, "!")));
    }

    public Task<string?> ProjectRoleAsync(Guid actor, Guid project, CancellationToken ct) =>
        db.Projects.Where(p => p.Id == project && p.DeletedAt == null)
            .Select(p => p.OwnerId == actor ? "owner" : db.ProjectMembers
                .Where(m => m.ProjectId == p.Id && m.UserId == actor).Select(m => m.Role).FirstOrDefault())
            .SingleOrDefaultAsync(ct);

    public Task<Dictionary<Guid, Guid>> ActiveAsync(Guid[] ids, CancellationToken ct) =>
        db.Requests.Where(r => ids.Contains(r.ChatId) && (r.Status == "queued" || r.Status == "processing"))
            .ToDictionaryAsync(r => r.ChatId, r => r.Id, ct);
}
