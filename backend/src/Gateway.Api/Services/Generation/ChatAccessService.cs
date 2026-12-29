using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Generation;

public sealed record ChatAccess(Chat Chat, string ActorLabel, string Role)
{
    public bool CanWrite => Role is "owner" or "editor";
}

public static class ChatAccessService
{
    // Caller holds access_gate in the same transaction as the protected operation.
    public static async Task<ChatAccess?> ResolveAsync(GatewayDbContext db, Guid actorId, Guid chatId,
        CancellationToken ct, bool track = true)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Access checks require an active transaction.");
        var user = await db.Users.AsNoTracking().Where(u =>
            u.Id == actorId && u.BlockedAt == null && u.DeletedAt == null && !u.MustChangePassword)
            .Select(u => u.DisplayName).SingleOrDefaultAsync(ct);
        if (user is null) return null;
        var query = db.Chats.FromSql($"SELECT * FROM backend.chats WHERE id = {chatId} FOR UPDATE");
        var chat = await (track ? query : query.AsNoTracking()).SingleOrDefaultAsync(ct);
        if (chat is null || chat.DeletedAt.HasValue) return null;
        if (chat.PersonalOwnerId.HasValue)
            return chat.PersonalOwnerId == actorId ? new(chat, user, "owner") : null;

        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p =>
            p.Id == chat.ProjectId && p.DeletedAt == null, ct);
        if (project is null) return null;
        if (project.OwnerId == actorId) return new(chat, user, "owner");
        var role = await db.ProjectMembers.Where(m => m.ProjectId == project.Id && m.UserId == actorId)
            .Select(m => m.Role).SingleOrDefaultAsync(ct);
        return role is null ? null : new(chat, user, role);
    }
}
