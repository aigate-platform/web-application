using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Mappings;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Controllers.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReadNotification([property: JsonRequired] bool Read);

public sealed record NotificationItem(Guid NotificationId, string Kind, DateTime CreatedAt, DateTime? ReadAt,
    string Message,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? IncidentId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ModelId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PeriodId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ThresholdPercent);

[ApiController]
[Route("api/v1/notifications")]
public sealed class NotificationsController(GatewayDbContext db, CurrentUser user) : ControllerBase
{
    private IQueryable<Notification> Visible(DateTime now)
    {
        var staff = user.Role is "administrator" or "moderator";
        return db.Notifications.AsNoTracking().Where(n => n.RecipientId == user.UserId &&
            (n.Kind == "quota_warning" || staff && db.Incidents.Any(i => i.Id == n.IncidentId && i.ExpiresAt > now)));
    }

    private IQueryable<NotificationItem> Items(IQueryable<Notification> rows) =>
        from n in rows
        join b in db.QuotaBuckets on n.QuotaBucketId equals b.Id into buckets
        from bucket in buckets.DefaultIfEmpty()
        select new NotificationItem(n.Id, n.Kind, n.CreatedAt, n.ReadAt,
            n.Kind == "quota_warning" ? $"Остаток квоты достиг порога {n.ThresholdPercent}%." :
            n.Kind == "dlp_error" ? "Ошибка проверки DLP." : "Обнаружено срабатывание правила DLP.",
            n.IncidentId, bucket == null ? null : bucket.ModelId,
            bucket == null ? null : $"{bucket.Period}:{bucket.StartsAt:yyyyMMddHH}", n.ThresholdPercent);

    [HttpGet]
    public async Task<ActionResult<JournalPage<NotificationItem>>> List(CancellationToken ct,
        [FromQuery(Name = "unread_only")] bool unreadOnly = false, Guid? cursor = null, [Range(1, 100)] int limit = 20)
    {
        var rows = Visible(await db.NowAsync(ct));
        // A caller may mark the last item read before requesting the next unread page.
        if (cursor is { } id)
        {
            var time = await rows.Where(n => n.Id == id).Select(n => (DateTime?)n.CreatedAt).SingleOrDefaultAsync(ct);
            if (time == null) return ApiErrors.FromStatus(400).Result(HttpContext);
            rows = rows.Where(n => n.CreatedAt < time || n.CreatedAt == time && n.Id.CompareTo(id) > 0);
        }
        if (unreadOnly) rows = rows.Where(n => n.ReadAt == null);
        var page = await Items(rows.OrderByDescending(n => n.CreatedAt).ThenBy(n => n.Id).Take(limit + 1)).ToArrayAsync(ct);
        return new JournalPage<NotificationItem>(page.Take(limit).ToArray(),
            page.Length > limit ? page[limit - 1].NotificationId : null);
    }

    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<NotificationItem>> MarkRead(Guid id, ReadNotification input, CancellationToken ct)
    {
        if (!input.Read) return ApiErrors.FromStatus(400).Result(HttpContext);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var rows = Visible(await db.NowAsync(ct)).Where(n => n.Id == id);
        if (!await rows.AnyAsync(ct) || !await db.MarkNotificationReadAsync(user.UserId, id, ct))
            return ApiErrors.FromStatus(404).Result(HttpContext);
        var item = await Items(rows).SingleOrDefaultAsync(ct);
        if (item == null) return ApiErrors.FromStatus(404).Result(HttpContext);
        await tx.CommitAsync(ct);
        return item;
    }
}
