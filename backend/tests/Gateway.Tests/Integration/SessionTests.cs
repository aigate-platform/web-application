using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Controllers;
using Gateway.Api.Extensions;
using Gateway.DataAccess.Entities;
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
    private string csrf = null!;
    private Session session = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration["Session:PublicOrigin"] = Origin;
        builder.Configuration["Session:TrustedProxy"] = "192.0.2.1";
        builder.Services.AddGatewayApi();
        builder.Services.AddControllers().AddApplicationPart(typeof(HealthController).Assembly);
        builder.Services.AddScoped(_ => postgres.OpenContext());
        builder.Services.AddGatewaySessions(builder.Configuration);
        builder.Services.AddSingleton<TimeProvider>(clock);
        var tokens = new SessionTokens(RandomNumberGenerator.GetBytes(32), clock);
        builder.Services.AddSingleton(tokens);

        await using var db = postgres.OpenContext();
        var user = new User { Login = Guid.NewGuid().ToString(), DisplayName = "Test",
            Role = "user", PasswordHash = "test", MustChangePassword = false };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        session = tokens.Create(user.Id, out token);
        csrf = tokens.CsrfToken(token);
        db.Sessions.Add(session);
        await db.SaveChangesAsync();

        app = builder.Build();
        app.UseGatewaySessions();
        app.MapControllers();
        app.MapPost("/api/v1/auth/login", () => Results.Ok()).AllowAnonymous();
        app.MapGet("/api/v1/auth/me", (CurrentUser actor) => actor);
        app.MapPost("/api/v1/auth/password", () => Results.NoContent());
        app.MapPost("/api/v1/auth/logout", () => Results.NoContent());
        app.MapGet("/api/v1/chats", () => Results.Ok());
        app.MapPost("/api/v1/chats", () => Results.Ok());
        app.MapGet("/api/v1/admin", () => Results.Ok()).RequireAuthorization(p => p.RequireRole("administrator"));
        app.MapGet("/internal/v1/probe", () => Results.Ok());
        await app.StartAsync();
        client = app.GetTestClient();
        client.BaseAddress = new Uri(Origin + "/api/v1/");
    }

    private async Task<HttpResponseMessage> Send(string path, string? cookie = null,
        string? origin = null, string? header = null, bool post = false)
    {
        using var request = new HttpRequestMessage(post ? HttpMethod.Post : HttpMethod.Get, path);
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
        var actor = await response.Content.ReadFromJsonAsync<CurrentUser>();
        Assert.Equal(new CurrentUser(session.UserId, session.Id, "user", false, false), actor);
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
        foreach (var path in new[] { "auth/password", "auth/logout" })
            Assert.Equal(HttpStatusCode.NoContent, (await Send(path, token, Origin, csrf, true)).StatusCode);
    }

    [Fact]
    public async Task LoginRequiresOriginAndMutationsRequireSessionBoundCsrf()
    {
        foreach (var origin in new[] { null, "null", Origin + ".other", "http://ui.test" })
            await AssertError(await Send("auth/login", origin: origin, post: true), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(HttpStatusCode.OK, (await Send("auth/login", origin: Origin, post: true)).StatusCode);
        await AssertError(await Send("chats", token, null, csrf, true), HttpStatusCode.Forbidden, "FORBIDDEN");
        await AssertError(await Send("chats", token, Origin, null, true), HttpStatusCode.Forbidden, "CSRF_INVALID");
        var other = app.Services.GetRequiredService<SessionTokens>().CsrfToken("another-session");
        await AssertError(await Send("chats", token, Origin, other, true), HttpStatusCode.Forbidden, "CSRF_INVALID");
        Assert.Equal(HttpStatusCode.OK, (await Send("chats", token, Origin, csrf, true)).StatusCode);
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
