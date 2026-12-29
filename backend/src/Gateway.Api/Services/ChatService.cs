using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Gateway.Api.Services;

public sealed class ChatService(GatewayDbContext db, ChatRepository chats,
    SessionRepository sessions, TimeProvider clock, SourceFileClient? sourceFiles = null)
{
    // Hold the access gate until all projections (including attachments) have been read.
    private async Task<IDbContextTransaction> BeginAsync(CurrentUser user, CancellationToken ct)
    {
        var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.LockAccessAsync(ct);
            var session = await sessions.ProfileAsync(user.UserId, user.SessionId, clock.GetUtcNow().UtcDateTime, ct);
            if (session == null || session.User.MustChangePassword) throw new AccessDeniedException();
            return tx;
        }
        catch
        {
            await tx.DisposeAsync();
            throw;
        }
    }

    private async Task<bool> CanWriteInVisibleScopeAsync(Guid actor, Guid? project, CancellationToken ct)
    {
        if (project == null) return true;
        var role = await chats.ProjectRoleAsync(actor, project.Value, ct) ?? throw new ResourceNotFoundException();
        return role is "editor" or "owner";
    }

    private static ChatCard Card(Chat c, bool write, Guid? active) =>
        new(c.Id, c.Title, c.ProjectId, c.CreatedAt, c.UpdatedAt, active, write);

    private Task<Guid?> ActiveAsync(Guid id, CancellationToken ct) =>
        db.Requests.Where(r => r.ChatId == id && (r.Status == "queued" || r.Status == "processing"))
            .Select(r => (Guid?)r.Id).SingleOrDefaultAsync(ct);

    public async Task<ChatCard> CreateAsync(CurrentUser user, CreateChatInput input, CancellationToken ct)
    {
        await using var tx = await BeginAsync(user, ct);
        var actor = user.UserId;
        if (input.ProjectId is Guid project && await chats.ProjectRoleAsync(actor, project, ct) is not ("owner" or "editor"))
            throw new AccessDeniedException();
        var now = await db.NowAsync(ct);
        var chat = new Chat { CreatedBy = actor, PersonalOwnerId = input.ProjectId == null ? actor : null,
            ProjectId = input.ProjectId, Title = input.Title.Trim(), CreatedAt = now, UpdatedAt = now };
        db.Chats.Add(chat);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Card(chat, true, null);
    }

    public async Task<ChatCard> GetAsync(CurrentUser user, Guid id, CancellationToken ct)
    {
        await using var tx = await BeginAsync(user, ct);
        var actor = user.UserId;
        var access = await ChatAccessService.ResolveAsync(db, actor, id, ct) ?? throw new ResourceNotFoundException();
        return Card(access.Chat, access.CanWrite, await ActiveAsync(id, ct));
    }

    public async Task<ChatCard> RenameAsync(CurrentUser user, Guid id, RenameChatInput input, CancellationToken ct)
    {
        await using var tx = await BeginAsync(user, ct);
        var actor = user.UserId;
        var access = await ChatAccessService.ResolveAsync(db, actor, id, ct);
        if (access is not { CanWrite: true }) throw new AccessDeniedException();
        access.Chat.Title = input.Title.Trim();
        access.Chat.UpdatedAt = await db.NowAsync(ct);
        await db.SaveChangesAsync(ct);
        var result = Card(access.Chat, true, await ActiveAsync(id, ct));
        await tx.CommitAsync(ct);
        return result;
    }

    private static async Task<(Chat[] Items, Guid? Next)> PageAsync(IQueryable<Chat> rows,
        Guid? cursor, int limit, CancellationToken ct)
    {
        if (cursor is Guid id)
        {
            var time = await rows.Where(c => c.Id == id).Select(c => (DateTime?)c.UpdatedAt)
                .SingleOrDefaultAsync(ct) ?? throw new BadHttpRequestException("Invalid cursor.");
            rows = rows.Where(c => c.UpdatedAt < time || c.UpdatedAt == time && c.Id.CompareTo(id) > 0);
        }
        var page = await rows.OrderByDescending(c => c.UpdatedAt).ThenBy(c => c.Id).Take(limit + 1).ToArrayAsync(ct);
        return page.Length > limit ? (page[..limit], page[limit - 1].Id) : (page, null);
    }

    public async Task<JournalPage<ChatCard>> ListAsync(CurrentUser user, Guid? project, Guid? cursor, int limit, CancellationToken ct)
    {
        await using var tx = await BeginAsync(user, ct);
        var actor = user.UserId;
        var write = await CanWriteInVisibleScopeAsync(actor, project, ct);
        var (page, next) = await PageAsync(chats.Visible(actor, project, false), cursor, limit, ct);
        if (page.Length == 0) return new([], null);
        var active = await chats.ActiveAsync(page.Select(c => c.Id).ToArray(), ct);
        return new(page.Select(c => Card(c, write, active.TryGetValue(c.Id, out var id) ? id : null)).ToArray(), next);
    }

    public async Task<JournalPage<ChatSearchHit>> SearchAsync(CurrentUser user, string query, Guid? project,
        Guid? cursor, int limit, CancellationToken ct)
    {
        await using var tx = await BeginAsync(user, ct);
        var actor = user.UserId;
        if (project != null) await CanWriteInVisibleScopeAsync(actor, project, ct);
        var term = query.Trim();
        var pattern = "%" + term.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
        var (page, next) = await PageAsync(chats.Search(actor, project, pattern), cursor, limit, ct);
        if (page.Length == 0) return new([], null);
        var ids = page.Select(c => c.Id).ToArray();
        var hits = await chats.Published.Where(m => ids.Contains(m.ChatId) && EF.Functions.ILike(m.Text, pattern, "!"))
            .GroupBy(m => m.ChatId).Select(g => g.OrderByDescending(m => m.CreatedAt).ThenBy(m => m.Id)
                .Select(m => new { m.ChatId, m.Id, m.Text }).First()).ToDictionaryAsync(m => m.ChatId, ct);
        return new(page.Select(c =>
        {
            if (!hits.TryGetValue(c.Id, out var hit)) return new ChatSearchHit(c.Id, c.ProjectId, c.Title, null, c.Title);
            var start = Math.Max(0, hit.Text.IndexOf(term, StringComparison.OrdinalIgnoreCase) - 60);
            var end = Math.Min(start + 180, hit.Text.Length);
            if (start > 0 && char.IsLowSurrogate(hit.Text[start])) start--;
            if (end < hit.Text.Length && char.IsLowSurrogate(hit.Text[end])) end++;
            return new ChatSearchHit(c.Id, c.ProjectId, c.Title, hit.Id, hit.Text[start..end]);
        }).ToArray(), next);
    }

    public Task<JournalPage<ChatMessage>> MessagesAsync(CurrentUser user, Guid chatId, Guid? cursor, int limit,
        CancellationToken ct) => AnswerSources.ReadAsync(user.UserId, sourceFiles,
            sources => ReadMessagesAsync(user, chatId, cursor, limit, sources, ct), ct);

    private async Task<JournalPage<ChatMessage>> ReadMessagesAsync(CurrentUser user, Guid chatId, Guid? cursor,
        int limit, AnswerSources sources, CancellationToken ct)
    {
        await using var tx = await BeginAsync(user, ct);
        var access = await ChatAccessService.ResolveAsync(db, user.UserId, chatId, ct, track: false)
            ?? throw new ResourceNotFoundException();
        return await ProjectMessagesAsync(chatId, cursor, limit, sources, access.Chat, ct);
    }

    internal async Task<JournalPage<ChatMessage>> ProjectMessagesAsync(Guid chatId, Guid? cursor,
        int limit, AnswerSources? sources, Chat room, CancellationToken ct)
    {
        var rows = chats.Published.Where(m => m.ChatId == chatId);
        if (cursor is Guid id)
        {
            var time = await rows.Where(m => m.Id == id).Select(m => (DateTime?)m.CreatedAt)
                .SingleOrDefaultAsync(ct) ?? throw new BadHttpRequestException("Invalid cursor.");
            rows = rows.Where(m => m.CreatedAt < time || m.CreatedAt == time && m.Id.CompareTo(id) < 0);
        }
        var page = await rows.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
            .Take(limit + 1).ToArrayAsync(ct);
        Guid? next = page.Length > limit ? page[limit - 1].Id : null;
        var items = page.Take(limit).Reverse().ToArray();
        if (items.Length == 0) return new([], null);
        var requests = items.Select(m => m.RequestId).Distinct().ToArray();
        var authors = items.Where(m => m.AuthorId != null).Select(m => m.AuthorId!.Value).Distinct().ToArray();
        var deleted = await db.Users.Where(u => authors.Contains(u.Id) && u.DeletedAt != null)
            .Select(u => u.Id).ToHashSetAsync(ct);
        var files = await db.RequestFiles.Where(f => requests.Contains(f.RequestId) &&
            !db.Requests.Any(r => r.Id == f.RequestId && r.ErrorCode == "FILE_BIND_FAILED") &&
            !db.FileAccessRevocations.Any(r => r.FileId == f.FileId && (r.ChatId == null || r.ChatId == chatId)))
            .OrderBy(f => f.Ordinal).Select(f => new { f.RequestId, f.FileId }).ToArrayAsync(ct);
        var fileIds = files.ToLookup(f => f.RequestId, f => f.FileId);
        var links = sources == null ? null : await sources.LoadAsync(db, room,
            items.Where(m => m.Role == "assistant").Select(m => m.RequestId).ToArray(), ct);
        var notices = await db.Requests.Where(r => requests.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Warnings, ct);
        return new(items.Select(m =>
        {
            MessageAuthor? author = m.AuthorId is Guid uid
                ? new(uid, m.AuthorLabel!, deleted.Contains(uid)) : null;
            return new ChatMessage(m.Id, chatId, m.RequestId, m.Role, m.Text, author, m.ModelId, m.CreatedAt,
                author == null ? [] : fileIds[m.RequestId].ToArray(), author == null && links != null ? links[m.RequestId].ToArray() : [],
                author == null ? JsonSerializer.Deserialize<PublicNotice[]>(notices[m.RequestId], JsonSerializerOptions.Web) ?? [] : []);
        }).ToArray(), next);
    }
}
