using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.DataAccess.Repositories;

public sealed class AuditRepository(GatewayDbContext db)
{
    public IQueryable<AuditEvent> Filter(DateTime now, DateTime? from, DateTime? to,
        Guid? actor, string? action, string? kind, string? target)
    {
        var rows = db.AuditEvents.AsNoTracking().Where(a => a.ExpiresAt > now);
        if (from.HasValue) rows = rows.Where(a => a.CreatedAt >= from);
        if (to.HasValue) rows = rows.Where(a => a.CreatedAt <= to);
        if (actor.HasValue) rows = rows.Where(a => a.ActorId == actor);
        if (action != null) rows = rows.Where(a => a.Action == action);
        if (kind != null) rows = rows.Where(a => a.TargetKind == kind);
        if (target != null) rows = rows.Where(a => a.TargetId == target);
        return rows;
    }
}
