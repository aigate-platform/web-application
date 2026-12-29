using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.DataAccess.Repositories;

public sealed class IncidentRepository(GatewayDbContext db)
{
    public IQueryable<Chat> VisibleChats(DateTime now) =>
        db.Chats.AsNoTracking().Where(c => c.DeletedAt == null || c.PurgeAfter > now);

    public IQueryable<Incident> Active(DateTime now) =>
        db.Incidents.AsNoTracking().Where(i => i.ExpiresAt > now);

    public Task<bool> LinkedAsync(Guid chat, Guid file, CancellationToken ct) =>
        (from f in db.RequestFiles
         join r in db.Requests on f.RequestId equals r.Id
         where r.ChatId == chat && r.ErrorCode != "FILE_BIND_FAILED" && f.FileId == file
         select f.FileId).AnyAsync(ct);
}
