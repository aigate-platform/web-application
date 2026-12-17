using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Gateway.Api.Controllers;
using Gateway.Api.Extensions;
using Gateway.Api.Mappings;
using Gateway.Api.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class PublicApiTests : IClassFixture<PublicApiFixture>
{
    private readonly HttpClient client;
    private readonly PublicApiFixture fixture;

    public PublicApiTests(PublicApiFixture fixture)
    {
        this.fixture = fixture;
        client = fixture.Client;
    }

    [Theory]
    [InlineData("missing", 404, "NOT_FOUND")]
    [InlineData("unauthorized", 401, "AUTH_REQUIRED")]
    [InlineData("forbidden", 403, "FORBIDDEN")]
    [InlineData("echo", 405, "METHOD_NOT_ALLOWED")]
    [InlineData("failure/InvalidCredentials", 401, "INVALID_CREDENTIALS")]
    [InlineData("failure/SessionExpired", 401, "SESSION_EXPIRED")]
    [InlineData("failure/PasswordChangeRequired", 403, "PASSWORD_CHANGE_REQUIRED")]
    [InlineData("failure/CsrfInvalid", 403, "CSRF_INVALID")]
    [InlineData("failure/ValidationError", 422, "VALIDATION_ERROR")]
    public async Task ErrorsUsePublicContract(string path, int status, string code)
    {
        using var response = await client.GetAsync(path);
        await AssertError(response, status, code);
    }

    [Fact]
    public async Task ServiceConflictRetainsRequestId()
    {
        var requestId = Guid.NewGuid();
        using var response = await client.GetAsync($"failure/StateConflict?requestId={requestId}");
        await AssertError(response, 409, "STATE_CONFLICT", requestId);
    }

    [Fact]
    public async Task MalformedJsonDoesNotExposeParserDetails()
    {
        using var body = new StringContent("{\"password\":\"sensitive-test-value\"", Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("echo", body);
        await AssertError(response, 400, "INVALID_REQUEST");
        Assert.DoesNotContain("sensitive-test-value", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("application/json", 400, "INVALID_REQUEST")]
    [InlineData("text/plain", 415, "UNSUPPORTED_MEDIA_TYPE")]
    public async Task InvalidInputUsesContract(string contentType, int status, string code)
    {
        using var body = new StringContent(contentType == "application/json" ? "" : "invalid", Encoding.UTF8, contentType);
        using var response = await client.PostAsync("echo", body);
        await AssertError(response, status, code);
    }

    [Fact]
    public async Task ExceptionsAndLogsDoNotExposeUserInput()
    {
        var secret = $"secret-{Guid.NewGuid():N}";
        using var request = new HttpRequestMessage(HttpMethod.Post, $"throw/{secret}?token={secret}");
        request.Headers.Add("X-Trace-Id", secret);
        request.Headers.Add("Cookie", $"session={secret}");
        request.Content = JsonContent.Create(new { password = secret });
        using var response = await client.SendAsync(request);
        await AssertError(response, 500, "INTERNAL_ERROR");
        Assert.DoesNotContain(secret, await response.Content.ReadAsStringAsync());
        var trace = response.Headers.GetValues("X-Trace-Id").Single();
        Assert.Contains(fixture.Logs, line => line.Contains(trace) && line.Contains("InvalidOperationException"));
        Assert.DoesNotContain(fixture.Logs, line => line.Contains(secret) || line.Contains("\"RequestPath\""));
    }

    [Fact]
    public async Task SuccessHasTraceAndNoStoreAndKeepsSnakeCase()
    {
        using var response = await client.PostAsJsonAsync("echo", new { password = "test" });
        Assert.Equal(200, (int)response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.NotEmpty(response.Headers.GetValues("X-Trace-Id").Single());
        Assert.Equal("{\"is_valid\":true}", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task HealthChecksKeepTheirOriginalContract()
    {
        using var response = await client.GetAsync("/health/live");
        Assert.Equal(200, (int)response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    private static async Task AssertError(HttpResponseMessage response, int status, string code, Guid? requestId = null)
    {
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var trace = Assert.Single(response.Headers.GetValues("X-Trace-Id"));
        Assert.False(string.IsNullOrWhiteSpace(trace));
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("message").GetString()));
        Assert.Equal(trace, error.GetProperty("trace_id").GetString());
        Assert.Equal(requestId.HasValue ? 4 : 3, error.EnumerateObject().Count());
        if (requestId.HasValue)
            Assert.Equal(requestId.Value, error.GetProperty("request_id").GetGuid());
    }
}

public sealed class PublicApiFixture : IAsyncLifetime, ILogEventSink
{
    private WebApplication app = null!;
    public HttpClient Client { get; private set; } = null!;
    public ConcurrentQueue<string> Logs { get; } = new();

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Database:Password"] = "unused-in-http-tests";
        builder.Services.AddSingleton<ILogEventSink>(this);
        builder.Services.AddGatewayLogging();
        builder.Services.AddDataAccess(builder.Configuration);
        builder.Services.AddGatewayApi();
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(HealthController).Assembly)
            .AddApplicationPart(typeof(ProbeController).Assembly);

        app = builder.Build();
        app.UsePublicApi();
        app.MapControllers();
        await app.StartAsync();
        Client = app.GetTestClient();
        Client.BaseAddress = new Uri("http://localhost/api/v1/probe/");
    }

    public void Emit(LogEvent logEvent)
    {
        using var writer = new StringWriter();
        new CompactJsonFormatter().Format(logEvent, writer);
        Logs.Enqueue(writer.ToString());
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await app.DisposeAsync();
    }
}

[ApiController]
[Route("api/v1/probe")]
public sealed class ProbeController : ControllerBase
{
    [HttpGet("unauthorized")]
    public IActionResult NoSession() => Unauthorized();

    [HttpGet("forbidden")]
    public IActionResult NoAccess() => StatusCode(403);

    [HttpGet("failure/{error}")]
    public IActionResult Failure(ServiceError error, Guid? requestId) =>
        new ServiceResult<string>.Failure(error, requestId).ToActionResult(HttpContext, Ok);

    [HttpPost("echo")]
    public IActionResult Echo(Input input) =>
        new ServiceResult<bool>.Success(input.Password.Length > 0)
            .ToActionResult(HttpContext, valid => Ok(new { IsValid = valid }));

    [HttpPost("throw/{token}")]
    public IActionResult Throw(Input input) => throw new InvalidOperationException(input.Password);

    public sealed record Input(string Password);
}
