using System.Text.Json;
using System.Text.Json.Serialization;
using Gateway.Api.Auth;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services;

public sealed record FileScope(string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ChatId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ProjectId = null);

public sealed record FileCard(Guid FileId, string Filename, long SizeBytes, string MediaType, FileScope Scope,
    string TextStatus, string IndexStatus,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Version = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ErrorCode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TextStage = null)
{
    internal FileCard Check(Guid? id = null)
    {
        if (FileId == Guid.Empty || id.HasValue && id != FileId || string.IsNullOrWhiteSpace(Filename) ||
            SizeBytes < 0 || string.IsNullOrWhiteSpace(MediaType) || Scope == null ||
            Scope.Kind is not ("personal" or "project" or "knowledge") ||
            (Scope.Kind == "project") != Scope.ProjectId.HasValue ||
            Scope.Kind == "knowledge" && Scope.ChatId.HasValue ||
            TextStatus is not ("uploaded" or "queued" or "processing" or "ready" or "failed") ||
            IndexStatus is not ("not_started" or "queued" or "processing" or "indexed" or "failed") ||
            (TextStatus == "processing" ? TextStage is not ("extracting" or "ocr") : TextStage != null))
            throw new PeerException(503);
        return this with { ErrorCode = ErrorCode is { Length: > 0 and <= 64 } &&
            ErrorCode.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_') ? ErrorCode : null };
    }
}

public sealed record FilePage(FileCard[] Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor);

public sealed class FileAccessService(GatewayDbContext db, CurrentUser user, ChatRepository chats, FileServiceClient client,
    JournalReader journal, SessionRepository sessions, TimeProvider clock)
{
    private async Task<FileScope> ResolveAsync(Guid? chat, Guid? project, bool write, CancellationToken ct)
    {
        var session = await sessions.ProfileAsync(user.UserId, user.SessionId, clock.GetUtcNow().UtcDateTime, ct);
        if (session == null || session.User.MustChangePassword) throw new PeerException(403);
        if (chat is Guid id)
        {
            var access = await ChatAccessService.ResolveAsync(db, user.UserId, id, ct, track: false);
            if (access == null || write && !access.CanWrite || project.HasValue && project != access.Chat.ProjectId)
                throw new PeerException(403);
            project = access.Chat.ProjectId;
        }
        else if (project is Guid pid)
        {
            var role = await chats.ProjectRoleAsync(user.UserId, pid, ct);
            if (role == null || write && role is not ("owner" or "editor")) throw new PeerException(403);
        }
        return new(project == null ? "personal" : "project", chat, project);
    }

    public async Task<FileScope> ScopeAsync(Guid? chat, Guid? project, bool write, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        return await ResolveAsync(chat, project, write, ct);
    }

    public async Task<FileCard> MetadataAsync(Guid id, bool knowledge, CancellationToken ct)
    {
        var path = knowledge ? "knowledge" : "files";
        var info = (await client.ReadAsync<FileCard>(HttpMethod.Get, $"{path}/{id}", user.UserId, null, ct)).Check(id);
        if (knowledge != (info.Scope.Kind == "knowledge") ||
            await db.FileAccessRevocations.AnyAsync(r => r.FileId == id && (r.ChatId == null || r.ChatId == info.Scope.ChatId), ct))
            throw new PeerException(404);
        if (!knowledge && info.Scope.ChatId == null && info.Scope.ProjectId == null) throw new PeerException(403);
        if (!knowledge && await ScopeAsync(info.Scope.ChatId, info.Scope.ProjectId, false, ct) != info.Scope)
            throw new PeerException(403);
        return info;
    }

    public async Task<FilePage> ListAsync(FileScope scope, string? cursor, int limit, CancellationToken ct,
        Guid? incident = null, Guid? owner = null, bool privileged = false)
    {
        var route = scope.Kind == "knowledge" ? $"knowledge?limit={limit}" : $"files?scope_kind={scope.Kind}&limit={limit}";
        if (scope.ChatId.HasValue) route += $"&chat_id={scope.ChatId}";
        if (scope.ProjectId.HasValue) route += $"&project_id={scope.ProjectId}";
        if (owner.HasValue) route += $"&owner_id={owner}";
        if (incident.HasValue) route += $"&incident_id={incident}";
        if (privileged && scope.ChatId.HasValue) route += "&include_deleted=true";
        if (cursor != null) route += "&cursor=" + Uri.EscapeDataString(cursor);
        var page = await client.ReadAsync<FilePage>(HttpMethod.Get, route, user.UserId, null, ct);
        if (page.Items == null || page.Items.Length > limit) throw new PeerException(503);
        var items = page.Items.Select(i => i?.Check() ?? throw new PeerException(503)).ToArray();
        if (items.Any(i => i.Scope.Kind != scope.Kind || i.Scope.ProjectId != scope.ProjectId ||
            scope.Kind == "personal" && scope.ChatId.HasValue && i.Scope.ChatId != scope.ChatId))
            throw new PeerException(503);
        if (privileged) return page with { Items = items };
        var ids = items.Select(i => i.FileId).ToArray();
        var revoked = await db.FileAccessRevocations.Where(r => ids.Contains(r.FileId))
            .Select(r => new { r.FileId, r.ChatId }).ToHashSetAsync(ct);
        var visible = items.Where(i => !revoked.Contains(new { i.FileId, ChatId = (Guid?)null }) &&
            !revoked.Contains(new { i.FileId, ChatId = scope.ChatId ?? i.Scope.ChatId }));
        if (scope.Kind == "personal")
        {
            var rooms = items.Select(i => i.Scope.ChatId).ToArray();
            var allowed = await db.Chats.Where(c => rooms.Contains(c.Id) && c.PersonalOwnerId == user.UserId &&
                c.DeletedAt == null).Select(c => c.Id).ToHashSetAsync(ct);
            visible = visible.Where(i => i.Scope.ChatId is Guid room && allowed.Contains(room));
        }
        return page with { Items = visible.ToArray() };
    }

    public async Task DeleteAsync(Guid id, bool knowledge, CancellationToken ct)
    {
        if (knowledge && user.Role != "administrator") throw new PeerException(403);
        var info = await MetadataAsync(id, knowledge, ct);
        PeerException? failure = null;
        if (knowledge)
        {
            // Once F05 starts, finish recording its outcome even if the browser disconnects.
            ct.ThrowIfCancellationRequested();
            ct = CancellationToken.None;
            try
            {
                var ack = await client.ReadAsync<Acknowledgement>(HttpMethod.Delete, $"knowledge/{id}", user.UserId, null, ct);
                if (!ack.Accepted) throw new PeerException(503);
            }
            catch (PeerException ex)
            {
                // Never repeat DELETE on a lost ACK. A read can confirm that the document disappeared.
                if (ex.Status is not (503 or 504) || !await KnowledgeUnavailableAsync(id, ct))
                {
                    await journal.RecordAsync("knowledge.delete", "knowledge", id.ToString(), await db.NowAsync(ct), ct, failed: true);
                    throw;
                }
                failure = ex;
            }
        }
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var now = await db.NowAsync(ct);
        if (!knowledge && await ResolveAsync(info.Scope.ChatId, info.Scope.ProjectId, true, ct) != info.Scope)
            throw new PeerException(403);
        if (await db.FileAccessRevocations.AnyAsync(r => r.FileId == id && r.ChatId == null, ct))
            throw new PeerException(404);
        db.FileAccessRevocations.Add(new FileAccessRevocation { FileId = id, RevokedAt = now });
        if (!knowledge)
        {
            var ttl = await db.GatewaySettings.Select(s => s.ChatRetentionSeconds).SingleAsync(ct);
            var scope = new DeletionScope(info.Scope.ChatId, info.Scope.ProjectId, now, now.AddSeconds(ttl), user.UserId);
            db.EnqueueLifecycle("hide", "file", id, now.AddMinutes(5), true, true,
                JsonSerializer.Serialize(scope, LifecycleService.Wire));
        }
        var kind = knowledge ? "knowledge" : "file";
        await journal.RecordAsync(kind + ".delete", kind, id.ToString(), now, ct, failed: failure != null);
        await tx.CommitAsync(ct);
        if (failure != null) throw failure;
    }

    private async Task<bool> KnowledgeUnavailableAsync(Guid id, CancellationToken ct)
    {
        try { await client.ReadAsync<FileCard>(HttpMethod.Get, $"knowledge/{id}", user.UserId, null, ct); }
        catch (PeerException ex) { return ex.Status is 404 or 410; }
        return false;
    }
}

public sealed record Acknowledgement(bool Accepted);
