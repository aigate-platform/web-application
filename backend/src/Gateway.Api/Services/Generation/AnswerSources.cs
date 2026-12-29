using System.Text.Json;
using Gateway.Api.Contracts;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Generation;

// Request-local evidence only. A row in request_sources is provenance, never a permission.
internal sealed class AnswerSources
{
    private readonly HashSet<SourceFileKey> pending = [];
    private IReadOnlyDictionary<SourceFileKey, SourceFile>? confirmed;
    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static async Task<T> ReadAsync<T>(Guid actor, SourceFileClient? client,
        Func<AnswerSources, Task<T>> readUnderGate, CancellationToken ct)
    {
        var links = new AnswerSources();
        var result = await readUnderGate(links);
        if (links.pending.Count == 0 || client == null) return result;

        // File can call B05. Release access_gate and all SQL locks before F02/F05, then
        // read the page again to catch a revoked session, removed member or deleted chat.
        links.confirmed = await client.ReadAsync(actor, links.pending, ct);
        return await readUnderGate(links);
    }

    public async Task<ILookup<Guid, PublicSource>> LoadAsync(GatewayDbContext db, Chat chat, Guid[] requests,
        CancellationToken ct)
    {
        var project = chat.ProjectId;
        var rows = await db.RequestSources.AsNoTracking().Where(s => requests.Contains(s.RequestId))
            .OrderBy(s => s.Ordinal).ToArrayAsync(ct);
        var messageIds = rows.Where(s => s.SourceKind == "message").Select(s => s.SourceId).Distinct().ToArray();
        var messages = messageIds.Length == 0 ? null : await (from m in db.Messages join room in db.Chats on m.ChatId equals room.Id
            where messageIds.Contains(m.Id) && room.DeletedAt == null &&
                (project != null ? room.ProjectId == project : room.Id == chat.Id)
            select new { m.Id, m.Version, m.ChatId }).ToDictionaryAsync(m => m.Id, ct);

        var scope = new Scope(project.HasValue ? "project" : "personal", chat.Id, project);
        var files = rows.Where(s => s.SourceKind == "file")
            .Select(s => new SourceRef("file", s.SourceId, s.Version, s.ChatId, s.ProjectId)).Distinct().ToArray();
        var allowed = (await AccessService.SourcesAsync(db, scope, files, ct))
            .Where(item => item.Allowed).Select(item => item.Source).ToHashSet();
        var links = new List<(Guid RequestId, PublicSource Source)>();
        foreach (var row in rows)
        {
            if (row.SourceKind == "message" && messages != null && messages.TryGetValue(row.SourceId, out var message)
                && message.Version == row.Version && (row.ChatId == null || row.ChatId == message.ChatId)
                && (row.ProjectId == null || row.ProjectId == project))
            {
                links.Add((row.RequestId, new("message", message.Id, row.Version, message.ChatId,
                    "Сообщение", $"/chats/{message.ChatId}#message-{message.Id}", project, Locator(row))));
            }
            else if (row.SourceKind == "file" && allowed.Contains(new("file", row.SourceId, row.Version, row.ChatId, row.ProjectId))
                && FileLink(row) is { } file)
            {
                links.Add((row.RequestId, file));
            }
        }
        return links.ToLookup(item => item.RequestId, item => item.Source);
    }

    private PublicSource? FileLink(RequestSource row)
    {
        var key = new SourceFileKey(row.SourceId, row.ChatId == null && row.ProjectId == null);
        if (confirmed == null)
        {
            pending.Add(key);
            return null;
        }
        var kind = key.Knowledge ? "knowledge" : row.ProjectId.HasValue ? "project" : "personal";
        if (!confirmed.TryGetValue(key, out var info) || info.Version != row.Version ||
            info.Scope.Kind != kind || info.Scope.ProjectId != row.ProjectId ||
            ((kind == "personal" || info.Scope.ChatId != null) && info.Scope.ChatId != row.ChatId)) return null;

        var href = kind switch
        {
            "knowledge" => $"/files?scope=knowledge&file_id={row.SourceId}",
            "project" => $"/files?scope=project&project_id={row.ProjectId}&file_id={row.SourceId}",
            _ => $"/files?file_id={row.SourceId}"
        };
        var label = info.Filename.Length <= 256 ? info.Filename : "Файл";
        return new("file", row.SourceId, row.Version, row.ChatId, label, href, row.ProjectId, Locator(row));
    }

    // Only the public locator fields can cross the API boundary.
    private static SourceLocator? Locator(RequestSource row)
    {
        if (row.Locator == null) return null;
        try
        {
            var value = JsonSerializer.Deserialize<SourceLocator>(row.Locator, Wire);
            if (value?.StartChar > value?.EndChar) return null;
            return value is { Page: < 1 } or { StartChar: < 0 } or { EndChar: < 0 }
                or { Section.Length: 0 } or { Sheet.Length: 0 } ? null : value;
        }
        catch (JsonException) { return null; }
    }
}
