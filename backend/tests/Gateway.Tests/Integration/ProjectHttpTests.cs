using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Entities;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    private static async Task<Guid> NewProjectAsync(HttpClient client, string title)
    {
        var card = await CatalogResponse(await client.PostAsJsonAsync("projects", new { title }), HttpStatusCode.Created);
        Assert.Equal("owner", card.GetProperty("my_role").GetString());
        Assert.Equal(title.Trim(), card.GetProperty("title").GetString());
        Assert.Equal(DateTimeKind.Utc, card.GetProperty("created_at").GetDateTime().Kind);
        return card.GetProperty("project_id").GetGuid();
    }

    [Fact]
    public async Task ProjectsHaveOneOwnerAndIsolatedPagesEvenForAdministrators()
    {
        await Seed();
        await using var app = await CatalogApp();
        using var owner = await InboxClient(app, actor);
        using var outsider = await InboxClient(app, await QuotaAdmin());
        var first = await NewProjectAsync(owner, "  Первый  ");
        var second = await NewProjectAsync(owner, "Второй");
        var hidden = await NewProjectAsync(outsider, "Чужой");
        await using var db = pg.OpenContext();
        Assert.False(await db.ProjectMembers.AnyAsync(m => m.ProjectId == first));
        var card = await CatalogResponse(await owner.GetAsync($"projects/{first}"));
        Assert.Equal(actor, card.GetProperty("owner_id").GetGuid());
        Assert.Equal(first, card.GetProperty("project_id").GetGuid());
        var page = await CatalogResponse(await owner.GetAsync("projects?limit=1"));
        var cursor = page.GetProperty("next_cursor").GetGuid();
        var rest = await CatalogResponse(await owner.GetAsync($"projects?limit=1&cursor={cursor}"));
        Assert.False(rest.TryGetProperty("next_cursor", out _));
        var ids = new[] { page, rest }.Select(p => Assert.Single(p.GetProperty("items").EnumerateArray())
            .GetProperty("project_id").GetGuid()).ToHashSet();
        Assert.True(ids.SetEquals([first, second]));
        await CatalogResponse(await owner.GetAsync($"projects?cursor={hidden}"), HttpStatusCode.BadRequest);
        await CatalogResponse(await outsider.GetAsync($"projects/{first}"), HttpStatusCode.NotFound);
        await CatalogResponse(await outsider.GetAsync($"projects/{first}/members"), HttpStatusCode.NotFound);
        await CatalogResponse(await outsider.PatchAsJsonAsync($"projects/{first}", new { title = "Other" }),
            HttpStatusCode.Forbidden);
        await CatalogResponse(await outsider.DeleteAsync($"projects/{first}"), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ProjectRejectsInvalidInputMissingSessionAndMissingCsrf()
    {
        await Seed();
        await using var app = await CatalogApp();
        using var owner = await InboxClient(app, actor);
        using var guest = app.GetTestClient();
        await CatalogResponse(await guest.GetAsync(owner.BaseAddress + "projects"), HttpStatusCode.Unauthorized);
        foreach (var query in new[] { "limit=0", "limit=101", "cursor=", "limit=1&limit=2", "cursor=bad" })
            await CatalogResponse(await owner.GetAsync("projects?" + query), HttpStatusCode.BadRequest);
        foreach (var title in new[] { "", "   ", new string('x', 257) })
            await CatalogResponse(await owner.PostAsJsonAsync("projects", new { title }), HttpStatusCode.BadRequest);
        await CatalogResponse(await owner.PostAsJsonAsync("projects", new { title = "x", owner_id = actor }),
            HttpStatusCode.BadRequest);
        var id = await NewProjectAsync(owner, "OK");
        await CatalogResponse(await owner.PatchAsJsonAsync($"projects/{id}", new { title = " " }), HttpStatusCode.BadRequest);
        owner.DefaultRequestHeaders.Remove("X-CSRF-Token");
        await CatalogResponse(await owner.PostAsJsonAsync("projects", new { title = "x" }), HttpStatusCode.Forbidden);
        await CatalogResponse(await owner.DeleteAsync($"projects/{id}"), HttpStatusCode.Forbidden);
        await using var db = pg.OpenContext();
        var only = await db.Projects.SingleAsync(p => p.OwnerId == actor);
        Assert.Equal("OK", only.Title);
        Assert.Null(only.DeletedAt);
    }

    [Fact]
    public async Task OwnerChangesMemberRoleAndRemovalRevokesEveryProjectRead()
    {
        var (project, first, second) = await InviteScenario();
        await using var app = await CatalogApp();
        using var owner = await InboxClient(app, actor);
        using var member = await InboxClient(app, first);
        using var otherUser = await InboxClient(app, second);
        var path = $"projects/{project}";
        var members = path + "/members";
        var target = $"{members}/{first}";
        var link = await CreateLink(owner, project, "viewer", 3600);
        await CatalogResponse(await member.PostAsJsonAsync(AcceptPath, new { token = link.Token }));
        await CatalogResponse(await otherUser.PostAsJsonAsync(AcceptPath, new { token = link.Token }));
        var visible = await CatalogResponse(await member.GetAsync("projects"));
        Assert.Equal("viewer", Assert.Single(visible.GetProperty("items").EnumerateArray()).GetProperty("my_role").GetString());
        var page = await CatalogResponse(await member.GetAsync(members + "?limit=2"));
        var rest = await CatalogResponse(await member.GetAsync($"{members}?cursor={page.GetProperty("next_cursor").GetGuid()}"));
        var roles = new[] { page, rest }.SelectMany(p => p.GetProperty("items").EnumerateArray())
            .ToDictionary(m => m.GetProperty("user_id").GetGuid(), m => m.GetProperty("role").GetString());
        Assert.Equal(3, roles.Count);
        Assert.Equal("owner", roles[actor]);
        Assert.Equal("viewer", roles[first]);
        Assert.Equal("viewer", roles[second]);
        await CatalogResponse(await owner.GetAsync($"{members}?cursor={Guid.NewGuid()}"), HttpStatusCode.BadRequest);
        await CatalogResponse(await owner.DeleteAsync($"{members}/{actor}"), HttpStatusCode.Forbidden);
        await CatalogResponse(await owner.PatchAsJsonAsync($"{members}/{actor}", new { role = "viewer" }), HttpStatusCode.Forbidden);
        await CatalogResponse(await owner.PatchAsJsonAsync(target, new { role = "owner" }), HttpStatusCode.BadRequest);
        await CatalogResponse(await member.PatchAsJsonAsync(path, new { title = "No" }), HttpStatusCode.Forbidden);
        var chatInput = new { title = "Shared chat", project_id = project };
        await CatalogResponse(await member.PostAsJsonAsync("chats", chatInput), HttpStatusCode.Forbidden);
        var changed = await CatalogResponse(await owner.PatchAsJsonAsync(target, new { role = "editor" }));
        Assert.Equal("editor", changed.GetProperty("role").GetString());
        Assert.Equal(first, changed.GetProperty("user_id").GetGuid());
        var renamed = await CatalogResponse(await member.PatchAsJsonAsync(path, new { title = "Renamed" }));
        Assert.Equal("editor", renamed.GetProperty("my_role").GetString());
        Assert.Equal("Renamed", renamed.GetProperty("title").GetString());
        await CatalogResponse(await member.DeleteAsync($"{members}/{second}"), HttpStatusCode.Forbidden);
        await CatalogResponse(await member.DeleteAsync(path), HttpStatusCode.Forbidden);
        var room = await CatalogResponse(await member.PostAsJsonAsync("chats", chatInput), HttpStatusCode.Created);
        var roomId = room.GetProperty("chat_id").GetGuid();
        var roomPath = $"chats/{roomId}";
        await CatalogResponse(await owner.PatchAsJsonAsync(target, new { role = "viewer" }));
        await CatalogResponse(await member.DeleteAsync(roomPath), HttpStatusCode.Forbidden);
        await CatalogResponse(await member.GetAsync(roomPath + "/messages"));
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync(target)).StatusCode);
        await CatalogResponse(await owner.DeleteAsync(target), HttpStatusCode.NotFound);
        foreach (var url in new[] { path, members, roomPath, roomPath + "/messages", $"chats?project_id={project}" })
            await CatalogResponse(await member.GetAsync(url), HttpStatusCode.NotFound);
        Assert.Empty((await member.GetFromJsonAsync<JsonElement>("projects")).GetProperty("items").EnumerateArray());
        var access = new AccessService(factory);
        foreach (var action in new[] { "retrieve", "read", "download", "upload" })
            Assert.False((await access.CheckAsync(new(action, new("project", roomId, project), first), default)).Allowed);
        await CatalogResponse(await otherUser.GetAsync(roomPath));
        await using var db = pg.OpenContext();
        var events = await db.AuditEvents.Where(e => e.TargetId == project.ToString()).ToArrayAsync();
        Assert.Equal(2, events.Count(e => e.Action == "project.member_role"));
        Assert.Single(events, e => e.Action == "project.member_removed" && e.ActorId == actor);
        Assert.DoesNotContain(events, e => e.SafeDetails.Contains("Renamed") || e.SafeDetails.Contains(link.Token));
    }

    [Fact]
    public async Task ProjectSoftDeleteHidesChatsAndInvalidatesLinksWithoutErasingContent()
    {
        var (project, memberId, otherId) = await InviteScenario();
        await using var app = await CatalogApp();
        using var owner = await InboxClient(app, actor);
        using var editor = await InboxClient(app, memberId);
        using var outsider = await InboxClient(app, otherId);
        var path = $"projects/{project}";
        var link = await CreateLink(owner, project, "editor", 86400);
        await CatalogResponse(await editor.PostAsJsonAsync(AcceptPath, new { token = link.Token }));
        var room = await CatalogResponse(await editor.PostAsJsonAsync("chats", new { project_id = project, title = "room" }),
            HttpStatusCode.Created);
        var roomId = room.GetProperty("chat_id").GetGuid();
        var deleted = await CatalogResponse(await owner.DeleteAsync(path));
        Assert.Equal(project, deleted.GetProperty("id").GetGuid());
        await CatalogResponse(await outsider.PostAsJsonAsync(AcceptPath, new { token = link.Token }), HttpStatusCode.NotFound);
        await CatalogResponse(await editor.GetAsync($"chats/{roomId}"), HttpStatusCode.NotFound);
        await CatalogResponse(await owner.GetAsync(path), HttpStatusCode.NotFound);
        await using var db = pg.OpenContext();
        var chatRow = await db.Chats.SingleAsync(c => c.Id == roomId);
        var row = await db.Projects.SingleAsync(p => p.Id == project);
        Assert.NotNull(row.DeletedAt);
        Assert.Equal(actor, row.DeletedBy);
        Assert.Equal(row.DeletedAt, chatRow.DeletedAt);
        Assert.Equal(actor, chatRow.DeletedBy);
        Assert.True(chatRow.PurgeAfter > row.DeletedAt);
        Assert.True(await db.LifecycleOperations.AnyAsync(o => o.Action == "hide" && o.TargetId == project));
        Assert.True(await db.AuditEvents.AnyAsync(e => e.TargetId == project.ToString() && e.Action == "project.delete"));
        Assert.True(await db.AuditEvents.AnyAsync(e => e.TargetId == roomId.ToString() && e.Action == "chat.delete"
            && e.ActorId == actor));
    }
}
