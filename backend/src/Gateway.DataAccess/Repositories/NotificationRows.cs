using Gateway.DataAccess.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Gateway.DataAccess.Repositories;

public static class NotificationRows
{
    // Repeated reads keep the first timestamp. A foreign ID behaves like a missing one.
    public static async Task<bool> MarkNotificationReadAsync(this GatewayDbContext db, Guid recipient, Guid id,
        CancellationToken ct)
    {
        var owned = db.Notifications.Where(n => n.RecipientId == recipient && n.Id == id);
        return await owned.Where(n => n.ReadAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(n => n.ReadAt, DateTime.UtcNow), ct) == 1
            || await owned.AnyAsync(ct);
    }
}
