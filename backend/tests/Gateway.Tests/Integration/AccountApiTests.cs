using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Controllers;
using Gateway.Api.Extensions;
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
        Assert.Equal(3, await db.AuditEvents.CountAsync(e => e.TargetId == id.ToString()));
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
        var id = await db.Users.Where(u => u.Login == "qa_user").Select(u => u.Id).SingleAsync();
        var editor = await db.Users.Where(u => u.Login == "qa_editor").Select(u => u.Id).SingleAsync();
        var project = await db.Projects.Where(p => p.OwnerId == id).Select(p => p.Id).SingleAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"admin/users/{id}")).StatusCode);
        Assert.Equal(editor, (await db.Projects.SingleAsync(p => p.Id == project)).OwnerId);
        Assert.False(await db.Chats.AnyAsync(c => c.PersonalOwnerId == id && c.DeletedAt == null));
        Assert.True(await db.Chats.AnyAsync(c => c.ProjectId == project && c.DeletedAt == null));
        Assert.True(await db.LifecycleOperations.AnyAsync(o => o.TargetKind == "personal_user" && o.TargetId == id));
        var deleted = await db.Users.SingleAsync(u => u.Id == id);
        Assert.Null(deleted.PasswordHash);
        Assert.Null(deleted.Login);
    }

    public async Task DisposeAsync() => await app.DisposeAsync();
}
