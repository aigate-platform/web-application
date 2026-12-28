using Gateway.Api.Services.Settings;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Controllers;
using Gateway.Api.Extensions;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class SessionTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Origin = "https://ui.test";
    private readonly Clock clock = new();
    private WebApplication app = null!;
    private HttpClient client = null!;
    private string token = null!;
    private readonly string login = Guid.NewGuid().ToString();
    private const string Initial = "Test-initial-123!";
    private string csrf = null!;
    private Session session = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration["Session:PublicOrigin"] = Origin;
        builder.Configuration["Session:TrustedProxy"] = "192.0.2.1";
        builder.Configuration["Session:LoginAttemptsPerMinute"] = "4";
        builder.Services.AddGatewayApi();
        builder.Services.AddControllers().AddApplicationPart(typeof(HealthController).Assembly);
        builder.Services.AddScoped(_ => postgres.OpenContext());
        builder.Services.AddGatewaySessions(builder.Configuration);
        builder.Services.AddSingleton<TimeProvider>(clock);
        var tokens = new SessionTokens(RandomNumberGenerator.GetBytes(32), clock);
        builder.Services.AddSingleton(tokens);

        await using var db = postgres.OpenContext();
        await new SettingsInitializer(db).InitializeAsync(default);
        var user = new User { Login = login, DisplayName = "Test",
            Role = "user", PasswordHash = ArgonPasswordHasher.Create(Initial), MustChangePassword = false };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        session = tokens.Create(user.Id, out token);
        csrf = tokens.CsrfToken(token);
        db.Sessions.Add(session);
        await db.SaveChangesAsync();

        app = builder.Build();
        app.UseGatewaySessions();
        app.MapControllers();
        app.MapGet("/api/v1/admin", () => Results.Ok()).RequireAuthorization(p => p.RequireRole("administrator"));
        app.MapGet("/internal/v1/probe", () => Results.Ok());
        await app.StartAsync();
        client = app.GetTestClient();
        client.BaseAddress = new Uri(Origin + "/api/v1/");
    }

    private async Task<HttpResponseMessage> Send(string path, string? cookie = null,
        string? origin = null, string? header = null, bool post = false, object? body = null)
    {
        using var request = new HttpRequestMessage(post ? HttpMethod.Post : HttpMethod.Get, path);
        if (body != null) request.Content = JsonContent.Create(body);
        if (cookie != null) request.Headers.Add("Cookie", $"{SessionTokens.CookieName}={cookie}");
        if (origin != null) request.Headers.Add("Origin", origin);
        if (header != null) request.Headers.Add("X-CSRF-Token", header);
        request.Headers.Add("X-Actor-Id", Guid.NewGuid().ToString());
        return await client.SendAsync(request);
    }

    private static async Task AssertError(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(code, body.GetProperty("code").GetString());
            Assert.Equal(response.Headers.GetValues("X-Trace-Id").Single(), body.GetProperty("trace_id").GetString());
            Assert.True(response.Headers.CacheControl?.NoStore);
        }
    }

    [Fact]
    public async Task OnlyVerifiedSessionsSupplyClaimsAndRoles()
    {
        await AssertError(await Send("chats"), HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
        await AssertError(await Send("chats", new string('a', 43)), HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
        await AssertError(await Send("admin", token), HttpStatusCode.Forbidden, "FORBIDDEN");
        using var response = await Send("auth/me", token);
        var profile = await response.Content.ReadFromJsonAsync<JsonElement>();
        var account = profile.GetProperty("account");
        Assert.Equal(session.UserId, account.GetProperty("user_id").GetGuid());
        Assert.Equal("user", account.GetProperty("role").GetString());
        Assert.False(account.GetProperty("is_primary_admin").GetBoolean());
        Assert.False(account.GetProperty("must_change_password").GetBoolean());
        Assert.False(account.TryGetProperty("password_hash", out _));
        Assert.Equal(csrf, profile.GetProperty("csrf_token").GetString());
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send("/internal/v1/probe", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send("missing")).StatusCode);
    }

    [Fact]
    public async Task SevenDaysAreAbsoluteAndCookieIsSecure()
    {
        Assert.Equal(TimeSpan.FromDays(7), session.ExpiresAt - session.CreatedAt);
        var context = new DefaultHttpContext();
        SessionTokens.SetCookie(context.Response, token, session.ExpiresAt);
        var cookie = context.Response.Headers.SetCookie.ToString().ToLowerInvariant();
        foreach (var part in new[] { "__host-gateway_session=", "secure", "httponly", "samesite=lax", "path=/", "expires=" })
            Assert.Contains(part, cookie);
        Assert.DoesNotContain("domain=", cookie);
        clock.Now = clock.Now.AddDays(7).AddSeconds(-1);
        Assert.Equal(HttpStatusCode.OK, (await Send("chats", token)).StatusCode);
        clock.Now = clock.Now.AddSeconds(1);
        await AssertError(await Send("chats", token), HttpStatusCode.Unauthorized, "SESSION_EXPIRED");
    }

    [Theory]
    [InlineData("blocked")]
    [InlineData("deleted")]
    [InlineData("revoked")]
    [InlineData("csrf")]
    public async Task AccountAndSessionAreRecheckedOnEveryRequest(string change)
    {
        Assert.Equal(HttpStatusCode.OK, (await Send("chats", token)).StatusCode);
        await using var db = postgres.OpenContext();
        var user = (await db.Users.FindAsync(session.UserId))!;
        var row = (await db.Sessions.FindAsync(session.Id))!;
        switch (change)
        {
            case "blocked": user.BlockedAt = clock.Now.UtcDateTime; break;
            case "deleted": user.Login = user.PasswordHash = null; user.DeletedAt = clock.Now.UtcDateTime; break;
            case "revoked": row.RevokedAt = clock.Now.UtcDateTime; break;
            case "csrf": row.CsrfDigest = new byte[32]; break;
        }
        await db.SaveChangesAsync();
        await AssertError(await Send("chats", token), HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
    }

    [Fact]
    public async Task InitialPasswordLimitsAccessToThreeOperations()
    {
        await using var db = postgres.OpenContext();
        (await db.Users.FindAsync(session.UserId))!.MustChangePassword = true;
        await db.SaveChangesAsync();
        await AssertError(await Send("chats", token), HttpStatusCode.Forbidden, "PASSWORD_CHANGE_REQUIRED");
        Assert.Equal(HttpStatusCode.OK, (await Send("auth/me", token)).StatusCode);
        using var denied = await Send("auth/password", token, Origin, csrf, true,
            new { current_password = "wrong", new_password = "Different-test-password" });
        await AssertError(denied, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        Assert.Equal(HttpStatusCode.NoContent, (await Send("auth/logout", token, Origin, csrf, true)).StatusCode);
        await AssertError(await Send("auth/me", token), HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
    }

    [Fact]
    public async Task LoginRequiresOriginAndMutationsRequireSessionBoundCsrf()
    {
        foreach (var origin in new[] { null, "null", Origin + ".other", "http://ui.test" })
            await AssertError(await Send("auth/login", origin: origin, post: true), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(HttpStatusCode.OK, (await Send("auth/login", origin: Origin, post: true, body: new { login, password = Initial })).StatusCode);
        await AssertError(await Send("chats", token, null, csrf, true), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertError(await Send("chats", token, Origin, null, true), HttpStatusCode.Forbidden, "CSRF_INVALID");
        var other = app.Services.GetRequiredService<SessionTokens>().CsrfToken("another-session");
        await AssertError(await Send("chats", token, Origin, other, true), HttpStatusCode.Forbidden, "CSRF_INVALID");
        Assert.Equal(HttpStatusCode.Created, (await Send("chats", token, Origin, csrf, true, new { title = "Test" })).StatusCode);
    }

    [Theory]
    [InlineData("192.0.2.1", 200)]
    [InlineData("192.0.2.2", 401)]
    public async Task ForwardedProtoIsTrustedOnlyFromNginx(string address, int expected)
    {
        var response = await app.GetTestServer().SendAsync(c =>
        {
            c.Connection.RemoteIpAddress = IPAddress.Parse(address);
            c.Request.Scheme = "http";
            c.Request.Method = "GET";
            c.Request.Path = "/api/v1/chats";
            c.Request.Headers["X-Forwarded-Proto"] = "https";
            c.Request.Headers.Cookie = $"{SessionTokens.CookieName}={token}";
        });
        Assert.Equal(expected, response.Response.StatusCode);
    }

    [Fact]
    public async Task LoginRateLimitDoesNotBlockSessionReads()
    {
        Task<HttpResponseMessage> Login(string password) =>
            Send("auth/login", origin: Origin, post: true, body: new { login, password });
        for (var i = 0; i < 4; i++)
            await AssertError(await Login("wrong"), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        await AssertError(await Login(Initial), HttpStatusCode.TooManyRequests, "RATE_LIMITED");
        using var profile = await Send("auth/me", token);
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
    }

    [Fact]
    public async Task RevokeAllIncludesSessionsIssuedByAFasterClock()
    {
        await using var db = postgres.OpenContext();
        var earlier = session.CreatedAt.AddSeconds(-5);
        Assert.Equal(1, await new SessionRepository(db).RevokeAsync(session.UserId, null, earlier, default));
        await AssertError(await Send("auth/me", token), HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
    }

    [Fact]
    public async Task FirstLoginRotatesCookieAndRevokesEveryPriorSession()
    {
        await using var db = postgres.OpenContext();
        (await db.Users.FindAsync(session.UserId))!.MustChangePassword = true;
        await db.SaveChangesAsync();
        Task<HttpResponseMessage> Login(string password) =>
            Send("auth/login", origin: Origin, post: true, body: new { login, password });
        static string Cookie(HttpResponseMessage message) =>
            message.Headers.GetValues("Set-Cookie").Single().Split(';')[0].Split('=')[1];

        await AssertError(await Send("auth/login", origin: Origin, post: true,
            body: new { login, password = Initial, role = "administrator", is_primary_admin = true }),
            HttpStatusCode.BadRequest, "INVALID_REQUEST");
        using var first = await Login(Initial);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var old = Cookie(first);
        var body = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("account").GetProperty("must_change_password").GetBoolean());
        var header = body.GetProperty("csrf_token").GetString();
        await AssertError(await Send("chats", old), HttpStatusCode.Forbidden, "PASSWORD_CHANGE_REQUIRED");
        await AssertError(await Send("auth/password", old, Origin, header, true,
            new { current_password = Initial, new_password = "short" }), HttpStatusCode.UnprocessableEntity, "VALIDATION_ERROR");
        const string next = "Another-test-password!";
        using var change = await Send("auth/password", old, Origin, header, true,
            new { current_password = Initial, new_password = next });
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);
        var fresh = Cookie(change);
        var updated = await change.Content.ReadFromJsonAsync<JsonElement>();
        var newHeader = updated.GetProperty("csrf_token").GetString();
        Assert.NotEqual(header, newHeader);
        Assert.NotEqual(old, fresh);
        Assert.False(updated.GetProperty("account").GetProperty("must_change_password").GetBoolean());
        foreach (var previous in new[] { old, token })
            await AssertError(await Send("auth/me", previous), HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
        await AssertError(await Login(Initial), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        Assert.Equal(HttpStatusCode.OK, (await Send("chats", fresh)).StatusCode);
        using var parallel = await Login(next);
        Assert.Equal(HttpStatusCode.OK, parallel.StatusCode);
        await AssertError(await Send("auth/logout", fresh, Origin, header, true), HttpStatusCode.Forbidden, "CSRF_INVALID");
        using var logout = await Send("auth/logout", fresh, Origin, newHeader, true);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Contains("__Host-gateway_session=;", logout.Headers.GetValues("Set-Cookie").Single());
        await AssertError(await Send("auth/me", fresh), HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
        Assert.Equal(HttpStatusCode.OK, (await Send("auth/me", Cookie(parallel))).StatusCode);
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (app is not null) await app.DisposeAsync();
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.Parse("2026-12-17T00:00:00Z");
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
