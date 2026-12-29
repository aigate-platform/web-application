using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Controllers.Api;

public sealed record AuditRecord(Guid AuditId, Guid? ActorId, string ActorLabel, string Action, string TargetKind,
    string TargetId, DateTime CreatedAt, string Outcome, string Summary);

[ApiController, PeerErrors, Authorize(Roles = "administrator"), Route("api/v1/admin/audit")]
public sealed class AuditController(AuditRepository repository, GatewayDbContext db, JournalReader journal) : ControllerBase
{
    internal static string Outcome(string details)
    {
        using var doc = JsonDocument.Parse(details);
        return doc.RootElement.ValueKind == JsonValueKind.Object &&
            doc.RootElement.TryGetProperty("outcome", out var value) && value.ValueKind == JsonValueKind.String &&
            value.GetString() == "failure" ? "failure" : "success";
    }

    [HttpGet]
    public async Task<JournalPage<AuditRecord>> List(DateTimeOffset? from, DateTimeOffset? to,
        [FromQuery(Name = "actor_id")] Guid? actor, [FromQuery] string? action,
        [FromQuery(Name = "target_kind")] string? kind, [FromQuery(Name = "target_id")] string? target,
        Guid? cursor, CancellationToken ct, [Range(1, 100)] int limit = 20)
    {
        if (from > to) throw new PeerException(400);
        var now = await db.NowAsync(ct);
        var rows = repository.Filter(now, from?.UtcDateTime, to?.UtcDateTime, actor, action, kind, target);
        if (cursor is Guid id)
        {
            var time = await rows.Where(a => a.Id == id).Select(a => (DateTime?)a.CreatedAt)
                .SingleOrDefaultAsync(ct) ?? throw new PeerException(400);
            rows = rows.Where(a => a.CreatedAt < time || a.CreatedAt == time && a.Id.CompareTo(id) > 0);
        }
        var page = await rows.OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id).Take(limit + 1).ToArrayAsync(ct);
        await journal.AuditAsync("audit.list", "audit", null, now, ct);
        return new(page.Take(limit).Select(a => new AuditRecord(a.Id, a.ActorId, a.ActorLabel, a.Action,
            a.TargetKind, a.TargetId, a.CreatedAt, Outcome(a.SafeDetails), $"{a.Action} · {a.TargetKind}")).ToArray(),
            page.Length > limit ? page[limit - 1].Id : null);
    }
}
