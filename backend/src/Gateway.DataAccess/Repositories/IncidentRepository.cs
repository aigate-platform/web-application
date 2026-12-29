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

    public async Task<HashSet<Guid>> LinkedFilesAsync(Guid chat, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        // request_files is committed before F01 bind. A worker claim or a subsequent publication
        // rejection proves the request passed bind. A queued row on its own does not.
        return await (from f in db.RequestFiles
                      join r in db.Requests on f.RequestId equals r.Id
                      where r.ChatId == chat && ids.Contains(f.FileId) && r.ErrorCode != "FILE_BIND_FAILED" &&
                          (r.ExecutionId != null || r.ErrorCode == "QUEUE_UNAVAILABLE")
                      select f.FileId).ToHashSetAsync(ct);
    }
}
