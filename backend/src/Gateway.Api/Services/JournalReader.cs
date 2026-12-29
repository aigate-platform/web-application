using System.ComponentModel.DataAnnotations;
using System.Data;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services;

public class JournalQuery
{
    [FromQuery(Name = "user_id")] public Guid? UserId { get; init; }
    public Guid? Cursor { get; init; }
    [Range(1, 100)] public int Limit { get; init; } = 20;
}

public sealed class IncidentQuery : JournalQuery
{
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    [FromQuery(Name = "model_id")] public Guid? ModelId { get; init; }
    [FromQuery(Name = "rule_id")] public string? RuleId { get; init; }
    [RegularExpression("^(masking|technical_error)$")] public string? Kind { get; init; }
}

public sealed class ChatQuery : JournalQuery
{
    [FromQuery(Name = "project_id")] public Guid? ProjectId { get; init; }
    public bool? Deleted { get; init; }
    public string? Q { get; init; }
}

public sealed class JournalReader(GatewayDbContext db, CurrentUser user)
{
    // Do not return privileged data unless the read has been recorded. Never log search or message text.
    internal Task AuditAsync(string action, string target, Guid? id, DateTime now, CancellationToken ct) =>
        RecordAsync(action, target, id?.ToString() ?? "journal", now, ct);

    internal async Task RecordAsync(string action, string target, string id, DateTime now, CancellationToken ct,
        bool failed = false)
    {
        var label = await db.Users.Where(u => u.Id == user.UserId).Select(u => u.DisplayName).SingleAsync(ct);
        var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync(ct);
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = user.UserId, ActorLabel = label, Action = action, TargetKind = target,
            TargetId = id, CreatedAt = now, ExpiresAt = now.AddSeconds(ttl),
            SafeDetails = failed ? """{"outcome":"failure"}""" : "{}"
        });
        await db.SaveChangesAsync(ct);
    }

    // Record a single outcome after File has accepted or rejected the request, before releasing the response.
    internal async Task<T> ReadAuditedAsync<T>(string action, string target, Guid id, Func<Task<T>> read,
        CancellationToken ct)
    {
        T value;
        try { value = await read(); }
        catch (PeerException)
        {
            await RecordAsync(action, target, id.ToString(), await db.NowAsync(ct), ct, failed: true);
            throw;
        }
        await AuditAsync(action, target, id, await db.NowAsync(ct), ct);
        return value;
    }

    private IQueryable<Incident> VisibleIncidents(DateTime now) =>
        db.Incidents.AsNoTracking().Where(i => i.ExpiresAt > now);

    private IQueryable<Chat> VisibleChats(DateTime now) =>
        db.Chats.AsNoTracking().Where(c => c.DeletedAt == null || c.PurgeAfter > now);

    private IQueryable<IncidentSummary> Summaries(IQueryable<Incident> incidents) =>
        from i in incidents
        join job in db.Requests on i.RequestId equals job.Id
        join actor in db.Users on i.ActorId equals actor.Id
        join m in db.Models on i.ModelId equals m.Id into models
        from model in models.DefaultIfEmpty()
        select new IncidentSummary(i.Id, i.RequestId, job.ChatId, i.ActorId,
            actor.DeletedAt == null ? actor.DisplayName : null, i.ModelId, model == null ? null : model.DisplayName,
            i.CreatedAt, i.Kind == "dlp_detection" ? "masking" : i.Kind, i.ReplacementCount,
            i.RuleIds, i.ErrorCode, job.Delivery ?? (job.DispatchId == null ? "not_sent" : "attempted_unknown"));

    public async Task<IncidentFilterOptions> IncidentOptionsAsync(CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var now = await db.NowAsync(ct);
        var incidents = VisibleIncidents(now);
        var users = await db.Users.Where(u => incidents.Any(i => i.ActorId == u.Id))
            .OrderBy(u => u.Id).Select(u => new IncidentUser(u.Id, u.DeletedAt == null ? u.DisplayName : null))
            .ToArrayAsync(ct);
        // Historical models remain selectable even when disabled for new requests.
        var models = await db.Models.Where(m => incidents.Any(i => i.ModelId == m.Id))
            .OrderBy(m => m.Id).Select(m => new IncidentModel(m.Id, m.DisplayName)).ToArrayAsync(ct);
        var rules = await incidents.SelectMany(i => i.RuleIds).Distinct().OrderBy(r => r)
            .Select(r => new IncidentRule(r)).ToArrayAsync(ct);
        await AuditAsync("incidents.filters", "incident", null, now, ct);
        await tx.CommitAsync(ct);
        return new(users, models, rules);
    }

    public async Task<JournalPage<IncidentSummary>> IncidentsAsync(IncidentQuery q, CancellationToken ct)
    {
        if (q.From > q.To) throw new BadHttpRequestException("Invalid period.");
        var now = await db.NowAsync(ct);
        var rows = VisibleIncidents(now);
        if (q.From is { } start) rows = rows.Where(i => i.CreatedAt >= start.UtcDateTime);
        if (q.To is { } end) rows = rows.Where(i => i.CreatedAt <= end.UtcDateTime);
        if (q.UserId.HasValue) rows = rows.Where(i => i.ActorId == q.UserId);
        if (q.ModelId.HasValue) rows = rows.Where(i => i.ModelId == q.ModelId);
        if (q.RuleId != null) rows = rows.Where(i => i.RuleIds.Contains(q.RuleId));
        if (q.Kind != null) rows = rows.Where(i => i.Kind == (q.Kind == "masking" ? "dlp_detection" : q.Kind));
        if (q.Cursor is { } cursor)
        {
            var time = await rows.Where(i => i.Id == cursor).Select(i => (DateTime?)i.CreatedAt)
                .SingleOrDefaultAsync(ct) ?? throw new BadHttpRequestException("Invalid cursor.");
            rows = rows.Where(i => i.CreatedAt < time || i.CreatedAt == time && i.Id.CompareTo(cursor) > 0);
        }
        var page = await Summaries(rows.OrderByDescending(i => i.CreatedAt).ThenBy(i => i.Id).Take(q.Limit + 1))
            .ToArrayAsync(ct);
        await AuditAsync("incidents.list", "incident", null, now, ct);
        return new(page.Take(q.Limit).ToArray(), page.Length > q.Limit ? page[q.Limit - 1].IncidentId : null);
    }

    public async Task<IncidentDetail?> IncidentAsync(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var now = await db.NowAsync(ct);
        var summary = await Summaries(VisibleIncidents(now).Where(i => i.Id == id)).SingleOrDefaultAsync(ct);
        if (summary == null) return null;
        var available = await VisibleChats(now).AnyAsync(c => c.Id == summary.ChatId, ct);
        OriginalMessage? message = null;
        if (available)
        {
            message = await (from m in db.Messages
                join a in db.Users on m.AuthorId equals a.Id
                where m.RequestId == summary.RequestId && m.ChatId == summary.ChatId && m.Role == "user"
                select new OriginalMessage(m.Id, m.ChatId, m.RequestId, m.Text,
                    new MessageAuthor(a.Id, a.DeletedAt == null ? a.DisplayName : "Удалённый пользователь",
                        a.DeletedAt != null), m.CreatedAt,
                    db.RequestFiles.Where(f => f.RequestId == m.RequestId).OrderBy(f => f.Ordinal)
                        .Select(f => f.FileId).ToArray())).SingleOrDefaultAsync(ct);
        }
        var context = available && await db.RequestPayloads
            .AnyAsync(p => p.RequestId == summary.RequestId && p.ExpiresAt > now, ct);
        await AuditAsync("incidents.read", "incident", id, now, ct);
        await tx.CommitAsync(ct);
        return new(summary, message, available, context);
    }

    private IQueryable<ServiceChat> ServiceChats(IQueryable<Chat> chats) =>
        from c in chats
        join p in db.Projects on c.ProjectId equals p.Id into projects
        from project in projects.DefaultIfEmpty()
        select new ServiceChat(c.Id, c.Title, c.ProjectId, project == null ? null : project.Title,
            c.DeletedAt, c.DeletedBy, c.PurgeAfter, c.PersonalOwnerId ?? project.OwnerId);

    public async Task<AdminChatFilterOptions> ChatOptionsAsync(CancellationToken ct)
    {
        var now = await db.NowAsync(ct);
        var chats = VisibleChats(now);
        var projects = await db.Projects.Where(p => chats.Any(c => c.ProjectId == p.Id))
            .OrderBy(p => p.Title).ThenBy(p => p.Id).Select(p => new ChatProject(p.Id, p.Title)).ToArrayAsync(ct);
        await AuditAsync("chats.filters", "chat", null, now, ct);
        return new(projects);
    }

    public async Task<JournalPage<ServiceChat>> ChatsAsync(ChatQuery q, CancellationToken ct)
    {
        var now = await db.NowAsync(ct);
        var rows = VisibleChats(now);
        if (q.ProjectId.HasValue) rows = rows.Where(c => c.ProjectId == q.ProjectId);
        if (q.UserId.HasValue) rows = rows.Where(c => c.PersonalOwnerId == q.UserId ||
            db.Projects.Any(p => p.Id == c.ProjectId && p.OwnerId == q.UserId));
        if (q.Deleted.HasValue) rows = rows.Where(c => (c.DeletedAt != null) == q.Deleted);
        if (q.Q != null) rows = rows.Where(c => c.Title.ToLower().Contains(q.Q.ToLower()));
        if (q.Cursor is { } cursor)
        {
            var time = await rows.Where(c => c.Id == cursor).Select(c => (DateTime?)c.UpdatedAt)
                .SingleOrDefaultAsync(ct) ?? throw new BadHttpRequestException("Invalid cursor.");
            rows = rows.Where(c => c.UpdatedAt < time || c.UpdatedAt == time && c.Id.CompareTo(cursor) > 0);
        }
        var page = await ServiceChats(rows.OrderByDescending(c => c.UpdatedAt).ThenBy(c => c.Id).Take(q.Limit + 1))
            .ToArrayAsync(ct);
        await AuditAsync("chats.list", "chat", null, now, ct);
        return new(page.Take(q.Limit).ToArray(), page.Length > q.Limit ? page[q.Limit - 1].ChatId : null);
    }

    public async Task<ServiceChat?> ChatAsync(Guid id, CancellationToken ct)
    {
        var now = await db.NowAsync(ct);
        var chat = await ServiceChats(VisibleChats(now).Where(c => c.Id == id)).SingleOrDefaultAsync(ct);
        if (chat != null) await AuditAsync("chats.read", "chat", id, now, ct);
        return chat;
    }

    public async Task<(bool Found, ServiceChat? Chat)> IncidentChatAsync(Guid id, CancellationToken ct)
    {
        var now = await db.NowAsync(ct);
        var linked = from i in VisibleIncidents(now)
                     join job in db.Requests on i.RequestId equals job.Id
                     where i.Id == id select job.ChatId;
        var chat = await ServiceChats(VisibleChats(now).Where(c => linked.Contains(c.Id))).SingleOrDefaultAsync(ct);
        if (chat == null) return (await linked.AnyAsync(ct), null);
        await AuditAsync("incidents.chat", "incident", id, now, ct);
        return (true, chat);
    }
}
