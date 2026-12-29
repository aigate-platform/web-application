using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Controllers;
using Gateway.Api.Extensions;
using Gateway.Api.Services;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.QaSeed;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class ChatApiTests(PostgresFixture pg) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Origin = "https://ui.test";
    private const string History = "20000000-0000-4000-8000-000000000002";
    private const string ProjectChat = "20000000-0000-4000-8000-000000000003";
    private WebApplication app = null!;

    private sealed class Factory(PostgresFixture fixture) : IDbContextFactory<GatewayDbContext>
    {
        public GatewayDbContext CreateDbContext() => fixture.OpenContext();
    }

    public async Task InitializeAsync()
    {
        await using var db = pg.OpenContext(owner: true);
        if (!await db.Users.AnyAsync()) await SyntheticSeed.ApplyAsync(db);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration["Session:PublicOrigin"] = Origin;
        builder.Services.AddGatewayApi();
        builder.Services.AddControllers().AddApplicationPart(typeof(HealthController).Assembly);
        builder.Services.AddScoped(_ => pg.OpenContext());
        builder.Services.AddSingleton<IDbContextFactory<GatewayDbContext>>(new Factory(pg));
        builder.Services.AddSingleton<LifecycleService>();
        builder.Services.AddGatewaySessions(builder.Configuration);
        app = builder.Build();
        app.UseGatewaySessions();
        app.MapControllers();
        await app.StartAsync();
    }

    private async Task<HttpClient> ClientAsync(string login)
    {
        await using var db = pg.OpenContext();
        var id = await db.Users.Where(u => u.Login == login).Select(u => u.Id).SingleAsync();
        var tokens = app.Services.GetRequiredService<SessionTokens>();
        db.Sessions.Add(tokens.Create(id, out var token));
        await db.SaveChangesAsync();
        var client = app.GetTestClient();
        client.BaseAddress = new Uri(Origin + "/api/v1/");
        client.DefaultRequestHeaders.Add("Cookie", $"{SessionTokens.CookieName}={token}");
        client.DefaultRequestHeaders.Add("Origin", Origin);
        client.DefaultRequestHeaders.Add("X-CSRF-Token", tokens.CsrfToken(token));
        return client;
    }

    [Fact]
    public async Task RevokedSessionCannotReadOrDeleteEvenAfterPassingMiddleware()
    {
        await using var db = pg.OpenContext();
        var chat = Guid.Parse(History);
        var owner = (await db.Chats.SingleAsync(c => c.Id == chat)).PersonalOwnerId!.Value;
        var session = app.Services.GetRequiredService<SessionTokens>().Create(owner, out _);
        session.RevokedAt = session.CreatedAt;
        db.Sessions.Add(session);
        await db.SaveChangesAsync();
        var stale = new CurrentUser(owner, session.Id, "user", false, false);
        await using var scope = app.Services.CreateAsyncScope();
        var chats = scope.ServiceProvider.GetRequiredService<ChatService>();
        var lifecycle = scope.ServiceProvider.GetRequiredService<LifecycleService>();
        await Assert.ThrowsAsync<AccessDeniedException>(() => chats.GetAsync(stale, chat, default));
        await Assert.ThrowsAsync<AccessDeniedException>(() => lifecycle.HideAsync(stale, chat, false, default));
        Assert.True(await db.Chats.AnyAsync(c => c.Id == chat && c.DeletedAt == null));
    }

    [Fact]
    public async Task PersonalCrudIsScopedAndHiddenAfterDelete()
    {
        using var owner = await ClientAsync("qa_user");
        using var other = await ClientAsync("qa_outside");
        var invalid = await owner.PostAsJsonAsync("chats", new { title = "test", personal_owner_id = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var create = await owner.PostAsJsonAsync("chats", new { title = "LK18 draft" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var card = await create.Content.ReadFromJsonAsync<JsonElement>();
        var id = card.GetProperty("chat_id").GetGuid();
        Assert.True(card.GetProperty("can_write").GetBoolean());
        Assert.Equal(JsonValueKind.Null, card.GetProperty("active_request_id").ValueKind);
        var path = $"chats/{id}";
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(path + "/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PatchAsJsonAsync(path, new { title = "other" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.PatchAsJsonAsync(path, new { title = "LK18 updated" })).StatusCode);
        Assert.Equal("LK18 updated", (await owner.GetFromJsonAsync<JsonElement>(path)).GetProperty("title").GetString());
        var hits = await owner.GetFromJsonAsync<JsonElement>("chats/search?q=lk18");
        Assert.Equal(id, Assert.Single(hits.GetProperty("items").EnumerateArray()).GetProperty("chat_id").GetGuid());
        Assert.Empty((await other.GetFromJsonAsync<JsonElement>("chats/search?q=lk18")).GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, (await owner.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(path)).StatusCode);
        Assert.Empty((await owner.GetFromJsonAsync<JsonElement>("chats/search?q=lk18")).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task InvalidProjectScopeAndCursorNeverFallBackToPersonalChats()
    {
        using var owner = await ClientAsync("qa_user");
        const string title = "Invalid project scope";
        using var invalid = await owner.PostAsJsonAsync("chats", new { title, project_id = (Guid?)null });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await using var db = pg.OpenContext();
        Assert.False(await db.Chats.AnyAsync(c => c.Title == title));
        var project = (await db.Chats.SingleAsync(c => c.Id == Guid.Parse(ProjectChat))).ProjectId;
        foreach (var prefix in new[] { "chats?", "chats/search?q=hello&" })
        {
            foreach (var suffix in new[] { "project_id=", $"project_id={project}&project_id={project}",
                         "cursor=", $"cursor={History}&cursor={History}" })
                Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync(prefix + suffix)).StatusCode);
        }
        var messages = $"chats/{History}/messages";
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync($"{messages}?cursor=")).StatusCode);
        var cursor = await db.Messages.Where(m => m.ChatId == Guid.Parse(History)).Select(m => m.Id).FirstAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync($"{messages}?cursor={cursor}&cursor={cursor}")).StatusCode);
    }

    [Fact]
    public async Task CursorReturnsOlderMessagesInChronologicalOrder()
    {
        using var owner = await ClientAsync("qa_user");
        var list = await owner.GetFromJsonAsync<JsonElement>("chats?limit=1");
        var after = list.GetProperty("next_cursor").GetGuid();
        var rest = await owner.GetFromJsonAsync<JsonElement>($"chats?cursor={after}");
        Assert.All(rest.GetProperty("items").EnumerateArray(), item =>
        {
            Assert.NotEqual(after, item.GetProperty("chat_id").GetGuid());
            Assert.Equal(JsonValueKind.Null, item.GetProperty("project_id").ValueKind);
        });
        var path = $"chats/{History}/messages?limit=2";
        var page = await owner.GetFromJsonAsync<JsonElement>(path);
        var rows = page.GetProperty("items");
        Assert.Equal("Синтетический ответ №2", rows[0].GetProperty("text").GetString());
        Assert.Equal("Синтетический запрос №3", rows[1].GetProperty("text").GetString());
        var cursor = page.GetProperty("next_cursor").GetGuid();
        var older = await owner.GetFromJsonAsync<JsonElement>($"{path}&cursor={cursor}");
        Assert.Equal("Синтетический ответ №1", older.GetProperty("items")[0].GetProperty("text").GetString());
        Assert.Equal("Синтетический запрос №2", older.GetProperty("items")[1].GetProperty("text").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync($"{path}&cursor={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync("chats?limit=101")).StatusCode);
        var hits = await owner.GetFromJsonAsync<JsonElement>("chats/search?q=запрос");
        Assert.Contains(hits.GetProperty("items").EnumerateArray(), hit =>
            hit.GetProperty("chat_id").GetString() == History && hit.GetProperty("message_id").ValueKind == JsonValueKind.String);
        Assert.Empty((await owner.GetFromJsonAsync<JsonElement>("chats/search?q=%25")).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task ViewerCannotRenameAndLosesHistoryAfterRevocation()
    {
        using var viewer = await ClientAsync("qa_viewer");
        var path = $"chats/{ProjectChat}";
        var chat = await viewer.GetFromJsonAsync<JsonElement>(path);
        var project = chat.GetProperty("project_id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"chats?project_id={project}")).StatusCode);
        Assert.False(chat.GetProperty("can_write").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PatchAsJsonAsync(path, new { title = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync(path + "/messages")).StatusCode);
        await using var db = pg.OpenContext(owner: true);
        var member = await db.ProjectMembers.SingleAsync(m => m.Role == "viewer");
        db.ProjectMembers.Remove(member);
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.GetAsync(path + "/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.GetAsync($"chats?project_id={project}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.GetAsync($"chats/search?q=hello&project_id={project}")).StatusCode);
        using var denied = await viewer.PostAsJsonAsync("chats", new { title = "Denied", project_id = project });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Empty((await viewer.GetFromJsonAsync<JsonElement>("chats/search?q=запрос")).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task ProjectMessagesKeepAuthorAtTimeOfPostingAfterAccountDeletion()
    {
        using var admin = await ClientAsync("qa_admin");
        using var owner = await ClientAsync("qa_user");
        var path = $"chats/{ProjectChat}/messages";
        async Task<JsonElement> ReadAuthorAsync()
        {
            var history = await owner.GetFromJsonAsync<JsonElement>(path);
            return Assert.Single(history.GetProperty("items").EnumerateArray(),
                item => item.GetProperty("role").GetString() == "user").GetProperty("author");
        }

        var original = await ReadAuthorAsync();
        var id = original.GetProperty("user_id").GetGuid();
        Assert.False(original.GetProperty("deleted").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsJsonAsync($"admin/users/{id}",
            new { display_name = "Renamed editor" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"admin/users/{id}")).StatusCode);
        var author = await ReadAuthorAsync();
        Assert.Equal(id, author.GetProperty("user_id").GetGuid());
        Assert.Equal(original.GetProperty("display_name").GetString(), author.GetProperty("display_name").GetString());
        Assert.True(author.GetProperty("deleted").GetBoolean());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ActiveRequestIsVisibleAndRevokedOrUnboundFilesDisappear(bool bindingFailed)
    {
        using var owner = await ClientAsync("qa_user");
        using var created = await owner.PostAsJsonAsync("chats", new { title = "Polling" });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("chat_id").GetGuid();
        await using var db = pg.OpenContext(owner: true);
        var actor = await db.Users.SingleAsync(u => u.Login == "qa_user");
        var request = Guid.NewGuid();
        var file = Guid.NewGuid();
        var now = DateTime.UtcNow;
        db.RequestAccounting.Add(new RequestAccounting { RequestId = request, ActorId = actor.Id,
            Status = "queued", AcceptedAt = now, IdempotencyDigest = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32),
            PayloadFingerprint = new byte[32] });
        db.Requests.Add(new GenerationRequest { Id = request, ChatId = id, SelectionMode = "auto",
            Status = "queued", DeadlineAt = now.AddMinutes(5), UpdatedAt = now });
        db.Messages.Add(new Message { RequestId = request, ChatId = id, Role = "user", Text = "File",
            AuthorId = actor.Id, AuthorLabel = actor.DisplayName, CreatedAt = now });
        db.RequestFiles.Add(new RequestFile { RequestId = request, FileId = file, Ordinal = 0 });
        await db.SaveChangesAsync();

        var card = await owner.GetFromJsonAsync<JsonElement>($"chats/{id}");
        Assert.Equal(request, card.GetProperty("active_request_id").GetGuid());
        var path = $"chats/{id}/messages";
        var first = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(file, first.GetProperty("items")[0].GetProperty("file_ids")[0].GetGuid());
        if (bindingFailed)
        {
            var finish = new FinalizationService(new Factory(pg), new RequestFingerprint(new byte[32]));
            Assert.True(await finish.RejectAsync(request, default, "FILE_BIND_FAILED"));
        }
        else
        {
            db.FileAccessRevocations.Add(new FileAccessRevocation { FileId = file, ChatId = id });
            await db.SaveChangesAsync();
        }
        var second = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Empty(second.GetProperty("items")[0].GetProperty("file_ids").EnumerateArray());
    }

    public async Task DisposeAsync() => await app.DisposeAsync();
}
