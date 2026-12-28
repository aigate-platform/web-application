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

public sealed class AccountApiTests(PostgresFixture pg) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Origin = "https://ui.test";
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
    public async Task CreateEditResetAndRevoke()
    {
        using var admin = await ClientAsync("qa_admin");
        const string url = "admin/users";
        var input = new { login = "lk17test", display_name = "Account", role = "user" };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(url,
            new { input.login, input.display_name, input.role, is_primary_admin = true })).StatusCode);
        using var response = await admin.PostAsJsonAsync(url, input);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("account").GetProperty("user_id").GetGuid();
        var password = created.GetProperty("initial_password").GetString()!;
        Assert.Equal(20, password.Length);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(url, input)).StatusCode);
        var path = $"{url}/{id}";
        var page = await admin.GetFromJsonAsync<JsonElement>(url + "?q=LK17TEST&role=user&status=active");
        Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.DoesNotContain(password, page.GetRawText());
        Assert.DoesNotContain("password_hash", page.GetRawText());
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsJsonAsync(path, new { display_name = "Updated" })).StatusCode);
        using var first = await ClientAsync(input.login);
        using var reset = await admin.PostAsync(path + "/reset-password", null);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.NotEqual(password, (await reset.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("initial_password").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.GetAsync("auth/me")).StatusCode);
        Assert.True((await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("must_change_password").GetBoolean());
        await using var db = pg.OpenContext();
        var actions = await db.AuditEvents.Where(e => e.TargetId == id.ToString()).Select(e => e.Action).ToListAsync();
        Assert.Equal(["user.create", "user.edit", "user.read", "user.reset"], actions.Order());
    }

    [Fact]
    public async Task DirectoryReadsRecordOnlyActorTargetAndRetention()
    {
        using var admin = await ClientAsync("qa_primary");
        await using var db = pg.OpenContext();
        var actor = await db.Users.SingleAsync(u => u.IsPrimaryAdmin);
        var id = await db.Users.Where(u => u.Login == "qa_mod").Select(u => u.Id).SingleAsync();
        var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync();
        using var list = await admin.GetAsync("admin/users?q=qa_mod");
        using var card = await admin.GetAsync($"admin/users/{id}");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.OK, card.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"admin/users/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("admin/users?role=invalid")).StatusCode);

        var events = await db.AuditEvents.Where(e => e.ActorId == actor.Id &&
            (e.Action == "user.list" || e.Action == "user.read")).ToListAsync();
        Assert.Equal(2, events.Count);
        Assert.Single(events, e => e.Action == "user.list" && e.TargetId == "directory");
        Assert.Single(events, e => e.Action == "user.read" && e.TargetId == id.ToString());
        Assert.All(events, e =>
        {
            Assert.Equal("user", e.TargetKind);
            Assert.Equal(actor.DisplayName, e.ActorLabel);
            Assert.Equal("{}", e.SafeDetails);
            Assert.Equal(e.CreatedAt.AddSeconds(ttl), e.ExpiresAt);
        });
    }

    [Fact]
    public async Task DirectoryReadsRecheckRevokedAdministratorSession()
    {
        await using var db = pg.OpenContext();
        var id = await db.Users.Where(u => u.Login == "qa_admin").Select(u => u.Id).SingleAsync();
        var session = app.Services.GetRequiredService<SessionTokens>().Create(id, out _);
        session.RevokedAt = session.CreatedAt;
        db.Sessions.Add(session);
        await db.SaveChangesAsync();

        var stale = new CurrentUser(id, session.Id, "administrator", false, false);
        await using var scope = app.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<AccountService>();
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.ListAsync(stale, null, null, null, null, 20, default));
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.GetAsync(stale, id, default));
    }

    [Fact]
    public async Task BlockAndUnblockNeverRestoreOldSessions()
    {
        using var mod = await ClientAsync("qa_mod");
        using var user = await ClientAsync("qa_outside");
        await using var db = pg.OpenContext();
        var id = (await db.Users.SingleAsync(u => u.Login == "qa_outside")).Id;
        var path = $"security/users/{id}";
        Assert.Equal(HttpStatusCode.Forbidden, (await mod.GetAsync("admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await mod.PostAsJsonAsync(path + "/block", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await user.GetAsync("auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await mod.PostAsync(path + "/unblock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await user.GetAsync("auth/me")).StatusCode);
    }

    [Fact]
    public async Task ProtectedAccountsCannotBeChanged()
    {
        using var admin = await ClientAsync("qa_admin");
        using var mod = await ClientAsync("qa_mod");
        await using var db = pg.OpenContext();
        var primary = (await db.Users.SingleAsync(u => u.IsPrimaryAdmin)).Id;
        var target = $"admin/users/{primary}";
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.DeleteAsync(target)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PatchAsJsonAsync(target, new { role = "user" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync(target + "/reset-password", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await mod.PostAsJsonAsync($"security/users/{primary}/block", new { })).StatusCode);
    }

    [Fact]
    public async Task DeletionPreservesSharedChatsAndTransfersOwnership()
    {
        using var admin = await ClientAsync("qa_admin");
        await using var db = pg.OpenContext();
        var owner = await db.Users.AsNoTracking().SingleAsync(u => u.Login == "qa_user");
        var id = owner.Id;
        var actor = await db.Users.SingleAsync(u => u.Login == "qa_admin");
        var editor = await db.Users.Where(u => u.Login == "qa_editor").Select(u => u.Id).SingleAsync();
        var project = await db.Projects.Where(p => p.OwnerId == id).Select(p => p.Id).SingleAsync();
        var personal = await db.Chats.Where(c => c.PersonalOwnerId == id && c.DeletedAt == null)
            .Select(c => c.Id).ToArrayAsync();
        var shared = await db.Chats.Where(c => c.ProjectId == project).Select(c => c.Id).SingleAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"admin/users/{id}")).StatusCode);
        Assert.Equal(editor, (await db.Projects.SingleAsync(p => p.Id == project)).OwnerId);
        Assert.False(await db.ProjectMembers.AnyAsync(m => m.ProjectId == project && m.UserId == editor));
        Assert.False(await db.Chats.AnyAsync(c => c.PersonalOwnerId == id && c.DeletedAt == null));
        Assert.True(await db.Chats.AnyAsync(c => c.ProjectId == project && c.DeletedAt == null));
        Assert.True(await db.LifecycleOperations.AnyAsync(o => o.TargetKind == "personal_user" && o.TargetId == id));
        var deleted = await db.Users.SingleAsync(u => u.Id == id);
        Assert.Null(deleted.PasswordHash);
        Assert.Null(deleted.Login);
        Assert.Equal(owner.DisplayName, deleted.DisplayName);
        var transfer = await db.AuditEvents.SingleAsync(e => e.TargetId == project.ToString());
        Assert.Equal("project.owner_changed", transfer.Action);
        Assert.Equal(actor.Id, transfer.ActorId);
        using var details = JsonDocument.Parse(transfer.SafeDetails);
        Assert.Equal(id, details.RootElement.GetProperty("previous_owner_id").GetGuid());
        Assert.Equal(editor, details.RootElement.GetProperty("new_owner_id").GetGuid());
        var audit = await db.AuditEvents.Where(e => e.Action == "chat.delete").ToListAsync();
        Assert.NotEmpty(personal);
        foreach (var chatId in personal)
            Assert.Single(audit, e => e.TargetId == chatId.ToString() && e.ActorId == actor.Id);
        Assert.DoesNotContain(audit, e => e.TargetId == shared.ToString());
    }

    [Fact]
    public async Task DeletingOnlyMemberAuditsProjectAndNewlyHiddenChatsOnce()
    {
        using var admin = await ClientAsync("qa_admin");
        await using var db = pg.OpenContext();
        var actor = await db.Users.SingleAsync(u => u.Login == "qa_admin");
        var owner = await db.Users.SingleAsync(u => u.Login == "qa_first");
        var project = new Project { Id = Guid.NewGuid(), OwnerId = owner.Id, Title = "Private project" };
        var live = new Chat { Id = Guid.NewGuid(), ProjectId = project.Id, CreatedBy = owner.Id, Title = "Private chat" };
        var earlier = DateTime.UtcNow.AddDays(-1);
        var hidden = new Chat { Id = Guid.NewGuid(), ProjectId = project.Id, CreatedBy = owner.Id, Title = "Hidden",
            DeletedAt = earlier, DeletedBy = owner.Id, PurgeAfter = earlier.AddDays(30) };
        db.AddRange(project, live, hidden);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var path = $"admin/users/{owner.Id}";
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(path)).StatusCode);
        var deletedAt = (await db.Users.SingleAsync(u => u.Id == owner.Id)).DeletedAt;
        Assert.NotNull(deletedAt);
        Assert.Equal(deletedAt, (await db.Projects.SingleAsync(p => p.Id == project.Id)).DeletedAt);
        Assert.Equal(deletedAt, (await db.Chats.SingleAsync(c => c.Id == live.Id)).DeletedAt);
        Assert.Equal(owner.Id, (await db.Chats.SingleAsync(c => c.Id == hidden.Id)).DeletedBy);
        var ttl = await db.GatewaySettings.Select(s => s.AuditRetentionSeconds).SingleAsync();
        var targets = new[] { owner.Id.ToString(), project.Id.ToString(), live.Id.ToString(), hidden.Id.ToString() };
        var audit = await db.AuditEvents.Where(e => targets.Contains(e.TargetId)).ToListAsync();
        Assert.Equal(3, audit.Count);
        Assert.Single(audit, e => e.Action == "user.delete" && e.TargetId == owner.Id.ToString());
        Assert.Single(audit, e => e.Action == "project.delete" && e.TargetId == project.Id.ToString());
        Assert.Single(audit, e => e.Action == "chat.delete" && e.TargetId == live.Id.ToString());
        Assert.All(audit, e =>
        {
            Assert.Equal(actor.Id, e.ActorId);
            Assert.Equal(actor.DisplayName, e.ActorLabel);
            Assert.Equal(deletedAt, e.CreatedAt);
            Assert.Equal(e.CreatedAt.AddSeconds(ttl), e.ExpiresAt);
            Assert.Equal("{}", e.SafeDetails);
        });
        Assert.True(await db.LifecycleOperations.AnyAsync(o => o.Action == "hide" && o.TargetId == project.Id));
        Assert.False(await db.LifecycleOperations.AnyAsync(o => o.TargetId == live.Id));
    }

    public async Task DisposeAsync() => await app.DisposeAsync();
}
