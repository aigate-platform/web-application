using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gateway.Api.Services.Settings;
using Gateway.DataAccess.Entities;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    private const string AcceptPath = "invitations/accept";
    private static string Invites(Guid project) => $"projects/{project}/invitations";

    private async Task<(Guid Project, Guid First, Guid Second)> InviteScenario()
    {
        await using var db = pg.OpenContext();
        await new SettingsInitializer(db).InitializeAsync(default);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var project = Guid.NewGuid();
        db.Users.AddRange(Person(actor), Person(first), Person(second));
        db.Projects.Add(new Project { Id = project, OwnerId = actor, Title = "Invitations" });
        await db.SaveChangesAsync();
        return (project, first, second);
    }

    private static async Task<(Guid Id, string Token)> CreateLink(HttpClient owner, Guid project, string role, int ttl)
    {
        using var response = await owner.PostAsJsonAsync(Invites(project), new { role, ttl_seconds = ttl });
        var body = await CatalogResponse(response, HttpStatusCode.Created);
        var card = body.GetProperty("invitation");
        Assert.Equal(project, card.GetProperty("project_id").GetGuid());
        Assert.Equal(role, card.GetProperty("role").GetString());
        Assert.Equal(JsonValueKind.Null, card.GetProperty("revoked_at").ValueKind);
        Assert.Equal(DateTimeKind.Utc, card.GetProperty("expires_at").GetDateTime().Kind);
        var url = new Uri(body.GetProperty("invite_url").GetString()!);
        Assert.Equal("https://ui.test/invite", url.GetLeftPart(UriPartial.Path));
        Assert.Empty(url.Query);
        var token = url.Fragment[1..];
        Assert.Matches("^[a-zA-Z0-9_-]{43}$", token);
        Assert.DoesNotContain(token, card.GetRawText());
        return (card.GetProperty("invite_id").GetGuid(), token);
    }

    [Fact]
    public async Task InviteHttpOwnerListsScopedPagesAndOnlyCreationReturnsSecret()
    {
        var (project, _, _) = await InviteScenario();
        await using var app = await CatalogApp();
        using var owner = await InboxClient(app, actor);
        await using var db = pg.OpenContext();
        var another = Guid.NewGuid();
        db.Projects.Add(new Project { Id = another, OwnerId = actor, Title = "Another" });
        await db.SaveChangesAsync();
        owner.DefaultRequestHeaders.Host = "other.test";
        var hours = new[] { 1, 24, 168 };
        var seen = new HashSet<Guid>();
        var tokens = new HashSet<string>();
        foreach (var hour in hours)
        {
            var (id, token) = await CreateLink(owner, project, "editor", hour * 3600);
            Assert.True(seen.Add(id));
            Assert.True(tokens.Add(token));
            var row = await db.Invitations.SingleAsync(i => i.Id == id);
            Assert.Equal(TimeSpan.FromHours(hour), row.ExpiresAt - row.CreatedAt);
            Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(token)), row.TokenDigest);
        }

        var foreign = await CreateLink(owner, another, "viewer", 3600);
        var path = Invites(project);
        await CatalogResponse(await owner.DeleteAsync($"{path}/{foreign.Id}"), HttpStatusCode.NotFound);
        await CatalogResponse(await owner.GetAsync($"{path}?cursor={foreign.Id}"), HttpStatusCode.BadRequest);
        await CatalogResponse(await owner.GetAsync($"{path}?limit=101"), HttpStatusCode.BadRequest);
        await CatalogResponse(await owner.GetAsync($"{path}?limit=1&limit=2"), HttpStatusCode.BadRequest);
        await CatalogResponse(await owner.GetAsync($"{path}?cursor="), HttpStatusCode.BadRequest);
        var page = await CatalogResponse(await owner.GetAsync(path + "?limit=2"));
        Assert.Equal(2, page.GetProperty("items").GetArrayLength());
        var next = page.GetProperty("next_cursor").GetGuid();
        var last = await CatalogResponse(await owner.GetAsync($"{path}?limit=2&cursor={next}"));
        Assert.Single(last.GetProperty("items").EnumerateArray());
        Assert.False(last.TryGetProperty("next_cursor", out _));
        foreach (var result in new[] { page, last })
        {
            Assert.DoesNotContain("invite_url", result.GetRawText());
            Assert.DoesNotContain("token", result.GetRawText());
            foreach (var token in tokens) Assert.DoesNotContain(token, result.GetRawText());
            foreach (var item in result.GetProperty("items").EnumerateArray())
                Assert.True(seen.Remove(item.GetProperty("invite_id").GetGuid()));
        }
        Assert.Empty(seen);
    }

    [Theory]
    [InlineData("viewer", "editor")]
    [InlineData("editor", "viewer")]
    public async Task InviteHttpConcurrentAcceptKeepsExistingRolesAndWritesOneAuditPerChange(string initial, string otherRole)
    {
        var (project, first, second) = await InviteScenario();
        await using var app = await CatalogApp();
        using var owner = await InboxClient(app, actor);
        using var one = await InboxClient(app, first);
        using var two = await InboxClient(app, second);
        var link = await CreateLink(owner, project, initial, 86400);
        var alternative = await CreateLink(owner, project, otherRole, 604800);
        async Task<bool> Join(HttpClient client, string token, string expectedRole)
        {
            using var response = await client.PostAsJsonAsync(AcceptPath, new { token });
            var result = await CatalogResponse(response);
            var card = result.GetProperty("project");
            Assert.Equal(project, card.GetProperty("project_id").GetGuid());
            Assert.Equal(actor, card.GetProperty("owner_id").GetGuid());
            Assert.Equal("Invitations", card.GetProperty("title").GetString());
            Assert.Equal(expectedRole, card.GetProperty("my_role").GetString());
            Assert.Equal(DateTimeKind.Utc, card.GetProperty("created_at").GetDateTime().Kind);
            Assert.DoesNotContain(token, result.GetRawText());
            return result.GetProperty("already_member").GetBoolean();
        }

        var parallel = await Task.WhenAll(Join(one, link.Token, initial), Join(one, link.Token, initial));
        Assert.Single(parallel, repeat => !repeat);
        Assert.True(await Join(one, alternative.Token, initial));
        Assert.True(await Join(owner, alternative.Token, "owner"));
        Assert.False(await Join(two, link.Token, initial));
        var path = Invites(project);
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"{path}/{link.Id}")).StatusCode);
        var list = await owner.GetFromJsonAsync<JsonElement>(path);
        var revoked = Assert.Single(list.GetProperty("items").EnumerateArray(),
            item => item.GetProperty("invite_id").GetGuid() == link.Id);
        Assert.Equal(DateTimeKind.Utc, revoked.GetProperty("revoked_at").GetDateTime().Kind);
        await using var db = pg.OpenContext();
        var members = await db.ProjectMembers.Where(m => m.ProjectId == project).ToArrayAsync();
        Assert.Equal(2, members.Length);
        Assert.All(members, m => Assert.Equal(initial, m.Role));
        Assert.DoesNotContain(members, m => m.UserId == actor);
        var changes = await db.AuditEvents.Where(e => e.TargetId == link.Id.ToString()).ToArrayAsync();
        Assert.Equal(4, changes.Length);
        Assert.Single(changes, e => e.Action == "invitation.create" && e.ActorId == actor);
        Assert.Single(changes, e => e.Action == "invitation.accept" && e.ActorId == first);
        Assert.Single(changes, e => e.Action == "invitation.accept" && e.ActorId == second);
        Assert.Single(changes, e => e.Action == "invitation.revoke" && e.ActorId == actor);
        Assert.All(changes, e =>
        {
            Assert.True(e.ExpiresAt > e.CreatedAt);
            Assert.DoesNotContain(link.Token, e.SafeDetails);
            Assert.DoesNotContain("token", e.SafeDetails);
        });
    }

    [Fact]
    public async Task InviteHttpInactiveLinksDeletedProjectsAndInvalidSessionsNeverAddMembers()
    {
        var (project, first, second) = await InviteScenario();
        await using var app = await CatalogApp();
        using var owner = await InboxClient(app, actor);
        using var user = await InboxClient(app, first);
        using var blocked = await InboxClient(app, second);
        using var guest = app.GetTestClient();
        guest.BaseAddress = owner.BaseAddress;
        var live = await CreateLink(owner, project, "editor", 3600);
        var expired = await CreateLink(owner, project, "viewer", 3600);
        var revoked = await CreateLink(owner, project, "editor", 3600);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"{Invites(project)}/{revoked.Id}")).StatusCode);
        await using var db = pg.OpenContext();
        var now = DateTime.UtcNow;
        await db.Invitations.Where(i => i.Id == expired.Id).ExecuteUpdateAsync(set =>
            set.SetProperty(i => i.CreatedAt, now.AddHours(-2)).SetProperty(i => i.ExpiresAt, now.AddHours(-1)));
        await db.Users.Where(u => u.Id == second).ExecuteUpdateAsync(set => set.SetProperty(u => u.BlockedAt, now));
        var input = new { token = live.Token };
        foreach (var unauthenticated in new[] { guest, blocked })
            await CatalogResponse(await unauthenticated.PostAsJsonAsync(AcceptPath, input), HttpStatusCode.Unauthorized);
        foreach (var token in new[] { expired.Token, revoked.Token })
        {
            var error = await CatalogResponse(await user.PostAsJsonAsync(AcceptPath, new { token }), HttpStatusCode.Gone);
            Assert.Equal("INVITATION_EXPIRED", error.GetProperty("code").GetString());
            Assert.DoesNotContain(token, error.GetRawText());
        }
        await CatalogResponse(await user.PostAsJsonAsync(AcceptPath, new { token = new string('X', 43) }), HttpStatusCode.NotFound);
        await CatalogResponse(await user.PostAsJsonAsync(AcceptPath, new { token = live.Token, role = "owner" }), HttpStatusCode.BadRequest);
        await CatalogResponse(await user.PostAsJsonAsync(AcceptPath, new { token = "" }), HttpStatusCode.BadRequest);
        await CatalogResponse(await owner.DeleteAsync($"projects/{project}"));
        await CatalogResponse(await user.PostAsJsonAsync(AcceptPath, input), HttpStatusCode.NotFound);
        Assert.False(await db.ProjectMembers.AnyAsync(m => m.ProjectId == project));
    }

    [Fact]
    public async Task InviteHttpRequiresOwnerAndCsrfAndValidatesRoleAndLifetime()
    {
        var (project, first, second) = await InviteScenario();
        await using var app = await CatalogApp();
        using var owner = await InboxClient(app, actor);
        using var editor = await InboxClient(app, first);
        using var outsider = await InboxClient(app, second);
        using var admin = await InboxClient(app, await QuotaAdmin());
        var path = Invites(project);
        var link = await CreateLink(owner, project, "editor", 3600);
        var accept = new { token = link.Token };
        await CatalogResponse(await editor.PostAsJsonAsync(AcceptPath, accept));
        var create = new { role = "viewer", ttl_seconds = 3600 };
        foreach (var client in new[] { editor, outsider, admin })
        {
            await CatalogResponse(await client.GetAsync(path), HttpStatusCode.NotFound);
            await CatalogResponse(await client.PostAsJsonAsync(path, create), HttpStatusCode.Forbidden);
            await CatalogResponse(await client.DeleteAsync($"{path}/{link.Id}"), HttpStatusCode.Forbidden);
        }
        foreach (var body in new object[] {
            new { role = "owner", ttl_seconds = 3600 }, new { role = "viewer", ttl_seconds = 1 },
            new { role = "editor", ttl_seconds = "3600" }, new { role = "editor" },
            new { role = "viewer", ttl_seconds = 3600, project_id = project } })
            await CatalogResponse(await owner.PostAsJsonAsync(path, body), HttpStatusCode.BadRequest);
        owner.DefaultRequestHeaders.Remove("X-CSRF-Token");
        outsider.DefaultRequestHeaders.Remove("X-CSRF-Token");
        await CatalogResponse(await owner.PostAsJsonAsync(path, create), HttpStatusCode.Forbidden);
        await CatalogResponse(await owner.DeleteAsync($"{path}/{link.Id}"), HttpStatusCode.Forbidden);
        await CatalogResponse(await outsider.PostAsJsonAsync(AcceptPath, accept), HttpStatusCode.Forbidden);
        await using var db = pg.OpenContext();
        var existing = await db.Invitations.SingleAsync(i => i.ProjectId == project);
        Assert.Null(existing.RevokedAt);
        Assert.False(await db.ProjectMembers.AnyAsync(m => m.UserId == second));
    }
}
