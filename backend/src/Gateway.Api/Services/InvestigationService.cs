using System.Security.Cryptography;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services;

public sealed record ContextPage(InvestigationContext[] Items,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? NextCursor);
public sealed record ContextFragment(string Id, string Text);
public sealed record InvestigationContext(Guid RequestId, Guid? ModelId, string Delivery, ContextFragment[] Fragments,
    string CheckId, DateTime CreatedAt);

public sealed class InvestigationService(GatewayDbContext db, CurrentUser user, JournalReader journal,
    IncidentRepository incidents, ChatService messages, FileAccessService files, FileServiceClient client, PayloadCipher cipher)
{
    private void RequireAccess(bool byIncident)
    {
        if (user.Role != "administrator" && !(byIncident && user.Role == "moderator"))
            throw new PeerException(403);
    }

    private async Task<GenerationRequest> RequestAsync(Guid id, bool byIncident, DateTime now, CancellationToken ct)
    {
        RequireAccess(byIncident);
        var requests = db.Requests.AsNoTracking();
        if (byIncident)
        {
            var incident = await incidents.Active(now).SingleOrDefaultAsync(i => i.Id == id, ct)
                ?? throw new PeerException(404);
            requests = requests.Where(r => r.Id == incident.RequestId);
        }
        else requests = requests.Where(r => r.Id == id);
        return await requests.SingleOrDefaultAsync(ct) ?? throw new PeerException(byIncident ? 410 : 404);
    }

    private async Task<Chat> RoomAsync(Guid id, bool byIncident, CancellationToken ct)
    {
        RequireAccess(byIncident);
        var now = await db.NowAsync(ct);
        var chat = byIncident ? (await RequestAsync(id, true, now, ct)).ChatId : id;
        return await incidents.VisibleChats(now).SingleOrDefaultAsync(c => c.Id == chat, ct)
            ?? throw new PeerException(byIncident ? 410 : 404);
    }

    public async Task<JournalPage<ChatMessage>> MessagesAsync(Guid id, bool byIncident, Guid? cursor,
        int limit, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var room = await RoomAsync(id, byIncident, ct);
        var page = await messages.ProjectMessagesAsync(room.Id, cursor, limit, null, room, ct);
        await journal.AuditAsync("investigation.messages", byIncident ? "incident" : "chat", id, await db.NowAsync(ct), ct);
        await tx.CommitAsync(ct);
        return page;
    }

    public async Task<ContextPage> ContextAsync(Guid id, bool byIncident, string? cursor,
        int limit, CancellationToken ct)
    {
        var now = await db.NowAsync(ct);
        var job = await RequestAsync(id, byIncident, now, ct);
        if (!await incidents.VisibleChats(now).AnyAsync(c => c.Id == job.ChatId, ct)) throw new PeerException(410);
        var rows = from p in db.RequestPayloads.AsNoTracking()
                   join d in db.DlpChecks on new { p.RequestId, p.CheckId } equals new { d.RequestId, d.CheckId }
                   where p.RequestId == job.Id && p.ExpiresAt > now && d.PayloadSha256 != null
                   select new { Payload = p, Check = d };
        if (cursor is string key)
        {
            var anchor = await rows.Where(x => x.Check.CheckId == key).SingleOrDefaultAsync(ct)
                ?? throw new PeerException(400);
            rows = rows.Where(x => x.Check.CreatedAt < anchor.Check.CreatedAt ||
                x.Check.CreatedAt == anchor.Check.CreatedAt && string.Compare(x.Check.CheckId, key) > 0);
        }
        var page = await rows.OrderByDescending(x => x.Check.CreatedAt).ThenBy(x => x.Check.CheckId)
            .Take(limit + 1).ToArrayAsync(ct);
        if (page.Length == 0 && cursor == null) throw new PeerException(410);
        // Keep the protected read behind the audit write. A failed decryption must not commit a successful view.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await journal.AuditAsync("investigation.context", "request", job.Id, now, ct);
        var items = new List<InvestigationContext>();
        now = await db.NowAsync(ct);
        foreach (var row in page.Take(limit))
        {
            JsonElement body;
            try { body = cipher.Decrypt(row.Payload, row.Check.PayloadSha256!, now) ?? throw new PeerException(410); }
            catch (Exception ex) when (ex is CryptographicException or PeerException)
            {
                await tx.RollbackAsync(ct);
                await journal.RecordAsync("investigation.context", "request", job.Id.ToString(), now, ct, failed: true);
                if (ex is CryptographicException) throw new PeerException(503);
                throw;
            }
            var fragments = body.GetProperty("messages").EnumerateArray().Select((m, i) =>
                new ContextFragment($"{i}:{m.GetProperty("role").GetString()}", m.GetProperty("content").GetString()!));
            var delivery = job.DispatchId.HasValue && job.DispatchCheckId == row.Check.CheckId
                ? job.Delivery ?? "attempted_unknown" : "not_sent";
            items.Add(new(job.Id, row.Check.ModelId, delivery, fragments.ToArray(), row.Check.CheckId, row.Check.CreatedAt));
        }
        await tx.CommitAsync(ct);
        return new(items.ToArray(), page.Length > limit ? page[limit - 1].Check.CheckId : null);
    }

    private async Task<FileCard[]> IncidentFilesAsync(Chat room, FileCard[] cards, CancellationToken ct)
    {
        // F02 can confirm a link created at upload, even before the file was sent in a message.
        // A project ID alone is insufficient. Require a matching attachment if File omitted chat_id.
        var unscoped = cards.Where(f => f.Scope.ChatId == null && room.ProjectId != null)
            .Select(f => f.FileId).ToArray();
        var linked = await incidents.LinkedFilesAsync(room.Id, unscoped, ct);
        var kind = room.ProjectId == null ? "personal" : "project";
        return cards.Where(f => f.Scope.Kind == kind && f.Scope.ProjectId == room.ProjectId &&
            (f.Scope.ChatId == room.Id || f.Scope.ChatId == null && linked.Contains(f.FileId))).ToArray();
    }

    public async Task<FilePage> FilesAsync(Guid id, bool byIncident, string? cursor, int limit, CancellationToken ct)
    {
        var room = await RoomAsync(id, byIncident, ct);
        var scope = new FileScope(room.ProjectId == null ? "personal" : "project", room.Id, room.ProjectId);
        return await journal.ReadAuditedAsync("investigation.files", byIncident ? "incident" : "chat", id, async () =>
        {
            var page = await files.ListAsync(scope, cursor, limit, ct, byIncident ? id : null, room.PersonalOwnerId, true);
            return byIncident ? page with { Items = await IncidentFilesAsync(room, page.Items, ct) } : page;
        }, ct);
    }

    public async Task<FilePage> PersonalAsync(Guid id, string? cursor, int limit, CancellationToken ct)
    {
        RequireAccess(false);
        if (!await db.Users.AnyAsync(u => u.Id == id, ct)) throw new PeerException(404);
        return await journal.ReadAuditedAsync("investigation.files", "user", id,
            () => files.ListAsync(new("personal"), cursor, limit, ct, owner: id, privileged: true), ct);
    }

    public async Task<IActionResult> OpenAsync(HttpContext context, Guid file, Guid? incident, bool preview,
        CancellationToken ct)
    {
        RequireAccess(incident.HasValue);
        var suffix = preview ? "preview" : "download";
        var room = incident is Guid id ? await RoomAsync(id, true, ct) : null;
        return await journal.ReadAuditedAsync("investigation." + suffix, "file", file, async () =>
        {
            var query = "include_deleted=true";
            if (room != null)
            {
                query += $"&incident_id={incident}";
                var info = (await client.ReadAsync<FileCard>(HttpMethod.Get, $"files/{file}?{query}",
                    user.UserId, null, ct)).Check(file);
                if ((await IncidentFilesAsync(room, [info], ct)).Length == 0) throw new PeerException(404);
            }
            return await client.StreamAsync(context, $"files/{file}/{suffix}?{query}", user.UserId, preview, ct);
        }, ct);
    }
}
