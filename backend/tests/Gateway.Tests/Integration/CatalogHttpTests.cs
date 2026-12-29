using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Controllers;
using Gateway.Api.Extensions;
using Gateway.Api.Services;
using Gateway.Api.Services.Generation;
using Gateway.Api.Services.Settings;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    private static readonly string ProviderSecret = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    private const string Root = "https://provider.invalid/v1";
    private static object NewModel => new
    {
        provider = "Demo", deployment_type = "external", provider_model_id = "demo-model", display_name = "Demo",
        tokenizer_profile = "demo", base_url = Root, api_key = ProviderSecret, enabled = true, context_window = 4096,
        max_input_tokens = 3000, max_output_tokens = 1024, generation_parameters = new { temperature = 0.5 },
        price_rub_per_token = 0.00000001m
    };

    private async Task<WebApplication> CatalogApp(string? policy = null, SourceFileClient? sourceFiles = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        var config = builder.Configuration;
        config["Session:PublicOrigin"] = "https://ui.test";
        config["LLM_PROVIDER_POLICY_PATH"] = policy;
        var profile = config.GetSection("Catalog:Profiles:0");
        profile["BaseUrl"] = Root;
        profile["ProviderModelId"] = "demo-model";
        profile["DeploymentType"] = "external";
        profile["TokenizerProfile"] = "demo";
        profile["ContextWindow"] = "4096";
        profile["Temperature"] = "true";
        builder.Services.AddGatewayApi();
        builder.Services.AddControllers().AddApplicationPart(typeof(HealthController).Assembly);
        builder.Services.AddScoped(_ => pg.OpenContext());
        builder.Services.AddSingleton<IDbContextFactory<GatewayDbContext>>(factory);
        builder.Services.AddGatewaySessions(config);
        builder.Services.AddGeneration(config);
        if (sourceFiles != null) builder.Services.AddSingleton(sourceFiles);
        builder.Services.AddSingleton(new ProviderKeys(RandomNumberGenerator.GetBytes(32)));
        var file = Path.GetTempFileName();
        try
        {
            // Grant every operation to each test identity in order to exercise the caller restrictions.
            var credentials = new[] { "Routing", "File", "ML" }.Select(caller =>
                new ServiceCredential(caller, "Backend", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(caller))),
                    ["settings", "models/connection", "models/availability"]));
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(credentials));
            config["INBOUND_SERVICE_CREDENTIALS_FILE"] = file;
            var app = builder.Build();
            _ = app.Services.GetRequiredService<ServiceCredentials>();
            app.UseSwagger();
            app.UseGatewaySessions();
            app.MapControllers();
            await app.StartAsync();
            return app;
        }
        finally { File.Delete(file); }
    }

    private static HttpClient CatalogServiceClient(WebApplication app, string caller)
    {
        var client = app.GetTestClient();
        client.BaseAddress = new Uri("https://backend.test/internal/v1/");
        client.DefaultRequestHeaders.Add("X-Trace-Id", "catalog-test");
        client.DefaultRequestHeaders.Authorization = new("Bearer", caller);
        return client;
    }

    private static async Task<JsonElement> CatalogResponse(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(ProviderSecret, body);
        Assert.DoesNotContain("\"api_key\"", body);
        Assert.DoesNotContain("ciphertext", body);
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    [Fact]
    public async Task CatalogSwaggerIncludesAllElevenOperations()
    {
        await using var app = await CatalogApp();
        using var client = app.GetTestClient();
        var document = await client.GetFromJsonAsync<JsonElement>("/swagger/v1/swagger.json");
        var paths = document.GetProperty("paths");
        foreach (var (path, method) in new (string, string)[]
        {
            ("/api/v1/models", "get"), ("/api/v1/settings/client", "get"),
            ("/api/v1/admin/models", "get"), ("/api/v1/admin/models", "post"),
            ("/api/v1/admin/models/{id}", "get"), ("/api/v1/admin/models/{id}", "patch"),
            ("/api/v1/admin/settings", "get"), ("/api/v1/admin/settings", "patch"),
            ("/internal/v1/settings", "get"), ("/internal/v1/models/{id}/connection", "get"),
            ("/internal/v1/models/{id}/availability", "post")
        })
            Assert.True(paths.GetProperty(path).TryGetProperty(method, out _), $"{method} {path}");
    }

    [Fact]
    public async Task CatalogAdminAllowsOnlyAdminAndValidWritesWithoutReturningKey()
    {
        await Seed();
        await using var app = await CatalogApp();
        using var admin = await InboxClient(app, await QuotaAdmin());
        using var user = await InboxClient(app, actor);
        using var moderator = await JournalClient(app, "moderator");
        using var guest = app.GetTestClient();
        const string path = "admin/models";
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("https://ui.test/api/v1/admin/models")).StatusCode);
        await CatalogResponse(await user.PostAsJsonAsync(path, NewModel), HttpStatusCode.Forbidden);
        await CatalogResponse(await moderator.GetAsync(path), HttpStatusCode.Forbidden);
        var model = await CatalogResponse(await admin.PostAsJsonAsync(path, NewModel), HttpStatusCode.Created);
        var id = model.GetProperty("model_id").GetGuid();
        var url = $"{path}/{id}";
        Assert.True(model.GetProperty("has_api_key").GetBoolean());
        Assert.False(model.GetProperty("available").GetBoolean());
        Assert.Equal(0.00000001m, model.GetProperty("price_rub_per_token").GetDecimal());
        Assert.Equal(Root, model.GetProperty("base_url").GetString());
        var loaded = await CatalogResponse(await admin.GetAsync(url));
        Assert.True(JsonElement.DeepEquals(model, loaded));
        await CatalogResponse(await admin.GetAsync($"{path}/{Guid.NewGuid()}"), HttpStatusCode.NotFound);
        await CatalogResponse(await admin.GetAsync(path + "?limit=0"), HttpStatusCode.BadRequest);
        await CatalogResponse(await admin.GetAsync(path + "?limit=101"), HttpStatusCode.BadRequest);
        await CatalogResponse(await admin.GetAsync(path + $"?cursor={Guid.NewGuid()}"), HttpStatusCode.BadRequest);
        var page = await CatalogResponse(await admin.GetAsync(path + "?limit=1"));
        var cursor = page.GetProperty("next_cursor").GetGuid();
        var next = await CatalogResponse(await admin.GetAsync($"{path}?limit=1&cursor={cursor}"));
        Assert.NotEqual(cursor, next.GetProperty("items")[0].GetProperty("model_id").GetGuid());
        foreach (var json in new[] { "{}", """{"display_name":null}""", """{"display_name":"a","display_name":"b"}""",
            """{"provider":"other"}""", """{"deployment_type":"local"}""", """{"available":true}""",
            """{"enabled":"false"}""", """{"generation_parameters":{"stream":true}}""",
            """{"price_rub_per_token":0.000000001}""", """{"base_url":"https://other.invalid"}""" })
            await CatalogResponse(await admin.PatchAsync(url, new StringContent(json, Encoding.UTF8, "application/json")),
                HttpStatusCode.BadRequest);
        var input = JsonSerializer.SerializeToNode(NewModel)!.AsObject();
        input.Remove("api_key");
        await CatalogResponse(await admin.PostAsJsonAsync(path, input), HttpStatusCode.BadRequest);
        var disabled = await CatalogResponse(await admin.PatchAsJsonAsync(url, new { display_name = "New", enabled = false }));
        Assert.Equal("New", disabled.GetProperty("display_name").GetString());
        Assert.False(disabled.GetProperty("enabled").GetBoolean());
        Assert.True(disabled.GetProperty("has_api_key").GetBoolean());
        var catalog = await CatalogResponse(await user.GetAsync("models"));
        Assert.DoesNotContain(id.ToString(), catalog.GetRawText());
        admin.DefaultRequestHeaders.Remove("X-CSRF-Token");
        await CatalogResponse(await admin.PatchAsJsonAsync(url, new { enabled = true }), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CatalogSettingsEnforceDistinctProjectionsAndAtomicValidation()
    {
        await Seed();
        await using var app = await CatalogApp();
        using var admin = await InboxClient(app, await QuotaAdmin());
        using var user = await InboxClient(app, actor);
        using var routing = CatalogServiceClient(app, "Routing");
        using var files = CatalogServiceClient(app, "File");
        using var ml = CatalogServiceClient(app, "ML");
        const string path = "admin/settings";
        await CatalogResponse(await user.GetAsync(path), HttpStatusCode.Forbidden);
        await CatalogResponse(await user.PatchAsJsonAsync(path, new { caveman_mode = "off" }), HttpStatusCode.Forbidden);
        var initial = await CatalogResponse(await admin.GetAsync(path));
        var version = (await CatalogResponse(await files.GetAsync("settings"))).GetProperty("settings_version").GetInt64();
        var patch = new { system_prompt = "private instruction", caveman_mode = "strong",
            compression = new { enabled = true, mode = "gentle" },
            file_limits = new { max_user_bytes = 9000, max_file_bytes = 800, max_attachments = 3 },
            quota_warning_percentages = new[] { 20, 10 } };
        var saved = await CatalogResponse(await admin.PatchAsJsonAsync(path, patch));
        Assert.Equal(patch.system_prompt, saved.GetProperty("system_prompt").GetString());
        await CatalogResponse(await admin.PatchAsJsonAsync(path, new { system_prompt = "invalid",
            compression = new { enabled = true, mode = "gentle", parameters = new { code = true } } }), HttpStatusCode.BadRequest);
        await CatalogResponse(await admin.PatchAsJsonAsync(path, new { retention = new { audit_retention_seconds = 20 } }),
            HttpStatusCode.BadRequest);
        await CatalogResponse(await admin.PatchAsJsonAsync(path, new { settings_version = 12 }), HttpStatusCode.BadRequest);
        Assert.True(JsonElement.DeepEquals(saved, await CatalogResponse(await admin.GetAsync(path))));
        var ui = await CatalogResponse(await user.GetAsync("settings/client"));
        Assert.Equal(2, ui.EnumerateObject().Count());
        Assert.Equal(3, ui.GetProperty("file_limits").GetProperty("max_attachments").GetInt32());
        Assert.Equal(9, ui.GetProperty("supported_extensions").GetArrayLength());
        var fileSettings = await CatalogResponse(await files.GetAsync("settings"));
        Assert.False(fileSettings.TryGetProperty("models", out _));
        Assert.False(fileSettings.TryGetProperty("system_prompt", out _));
        Assert.Equal(version + 1, fileSettings.GetProperty("settings_version").GetInt64());
        var routingSettings = await CatalogResponse(await routing.GetAsync("settings"));
        Assert.True(routingSettings.TryGetProperty("models", out _));
        Assert.DoesNotContain("base_url", routingSettings.GetRawText());
        Assert.DoesNotContain(patch.system_prompt, routingSettings.GetRawText());
        await CatalogResponse(await ml.GetAsync("settings"), HttpStatusCode.Forbidden);
        await CatalogResponse(await admin.PatchAsJsonAsync(path, initial));
    }

    [Fact]
    public async Task CatalogRoutingRequiresCurrentExecutionAndVersionOrIsolatedProbe()
    {
        await Seed();
        await using var app = await CatalogApp();
        using var admin = await InboxClient(app, await QuotaAdmin());
        using var routing = CatalogServiceClient(app, "Routing");
        using var files = CatalogServiceClient(app, "File");
        using var ml = CatalogServiceClient(app, "ML");
        var created = await CatalogResponse(await admin.PostAsJsonAsync("admin/models", NewModel), HttpStatusCode.Created);
        var id = created.GetProperty("model_id").GetGuid();
        var url = $"models/{id}/connection";
        var observe = $"models/{id}/availability";
        var settings = await CatalogResponse(await routing.GetAsync("settings"));
        var entry = settings.GetProperty("models").EnumerateArray().Single(m => m.GetProperty("model_id").GetGuid() == id);
        Assert.False(entry.GetProperty("available").GetBoolean());
        var version = entry.GetProperty("model_config_version").GetInt64();
        var at = DateTime.UtcNow.AddSeconds(-5);
        var observation = new { model_config_version = version,
            observed_at = at.AddTicks(7 - at.Ticks % TimeSpan.TicksPerMicrosecond), available = true };
        await CatalogResponse(await files.GetAsync(url), HttpStatusCode.Forbidden);
        await CatalogResponse(await ml.GetAsync(url), HttpStatusCode.Forbidden);
        await CatalogResponse(await files.PostAsJsonAsync(observe, observation), HttpStatusCode.Forbidden);
        await CatalogResponse(await routing.GetAsync("http://backend.test/internal/v1/" + url), HttpStatusCode.Unauthorized);
        var probe = await routing.GetAsync(url);
        Assert.True(probe.Headers.CacheControl?.NoStore);
        var connection = await probe.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(ProviderSecret, connection.GetProperty("api_key").GetString());
        Assert.Equal(version, connection.GetProperty("model_config_version").GetInt64());
        await CatalogResponse(await routing.PostAsJsonAsync(observe, new { available = true }), HttpStatusCode.BadRequest);
        await CatalogResponse(await routing.PostAsJsonAsync(observe, observation));
        await CatalogResponse(await routing.PostAsJsonAsync(observe, observation), HttpStatusCode.Conflict);

        var text = new MessageSend("Hello", new("manual", id), [], []);
        var accepted = Assert.IsType<ServiceResult<AcceptedMessage>.Success>(
            await Api.AcceptAsync(actor, chat, "catalog", text, default)).Value;
        var job = await Work.ClaimAsync(accepted.RequestId, "worker", default);
        routing.DefaultRequestHeaders.Add("X-Request-Id", job.RequestId.ToString());
        await CatalogResponse(await routing.GetAsync(url), HttpStatusCode.BadRequest);
        routing.DefaultRequestHeaders.Add("X-Execution-Id", Guid.NewGuid().ToString());
        await CatalogResponse(await routing.GetAsync(url), HttpStatusCode.Conflict);
        routing.DefaultRequestHeaders.Remove("X-Execution-Id");
        routing.DefaultRequestHeaders.Add("X-Execution-Id", job.ExecutionId.ToString());
        await CatalogResponse(await routing.GetAsync(url), HttpStatusCode.Conflict);
        await Work.ContextAsync(job.RequestId, job.ExecutionId, default);
        Assert.Equal(HttpStatusCode.OK, (await routing.GetAsync(url)).StatusCode);

        var change = await CatalogResponse(await admin.PatchAsJsonAsync($"admin/models/{id}", new { price_rub_per_token = 1 }));
        Assert.False(change.GetProperty("available").GetBoolean());
        await CatalogResponse(await routing.PostAsJsonAsync(observe, observation), HttpStatusCode.Conflict);
        await CatalogResponse(await routing.PostAsJsonAsync(observe, new { model_config_version = version + 1,
            available = true, observed_at = DateTime.UtcNow.AddSeconds(-1) }));
        var stale = await CatalogResponse(await routing.GetAsync(url), HttpStatusCode.Conflict);
        Assert.Equal("CONFIG_CHANGED", stale.GetProperty("code").GetString());
        await CatalogResponse(await admin.PatchAsJsonAsync($"admin/models/{id}", new { enabled = false }));
        routing.DefaultRequestHeaders.Remove("X-Request-Id");
        routing.DefaultRequestHeaders.Remove("X-Execution-Id");
        await CatalogResponse(await routing.GetAsync(url), HttpStatusCode.NotFound);
        var after = await CatalogResponse(await routing.GetAsync("settings"));
        Assert.DoesNotContain(id.ToString(), after.GetRawText());
    }

    [Fact]
    public async Task CatalogPolicyFileOverridesLocalConfigAndLocalConnectionOmitsKey()
    {
        await Seed();
        var policy = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(policy, """
                {
                  "api_format":"openai_chat_completions_compatible",
                  "external_api_roots":[],
                  "local_api_root":{
                    "base_url":"https://llama.invalid:8080/v1","probe_path":"/health","probe_kind":"local_health",
                    "allowed_model_profiles":[{"provider_model_id":"demo-model","tokenizer_profile":"demo",
                      "output_limit_field":"max_tokens","optional_parameters":["temperature"]}]
                  },
                  "tokenizer_profiles":{"demo":{"artifact_path":"/synthetic"}}
                }
                """);
            await using var app = await CatalogApp(policy);
            using var admin = await InboxClient(app, await QuotaAdmin());
            using var routing = CatalogServiceClient(app, "Routing");
            await CatalogResponse(await admin.PostAsJsonAsync("admin/models", NewModel), HttpStatusCode.BadRequest);
            var input = JsonSerializer.SerializeToNode(NewModel)!.AsObject();
            input["base_url"] = "https://llama.invalid:8080/v1";
            input["deployment_type"] = "local";
            input.Remove("api_key");
            var created = await CatalogResponse(await admin.PostAsJsonAsync("admin/models", input), HttpStatusCode.Created);
            Assert.False(created.GetProperty("has_api_key").GetBoolean());
            var url = $"models/{created.GetProperty("model_id").GetGuid()}/connection";
            var probe = await CatalogResponse(await routing.GetAsync(url));
            Assert.Equal("local", probe.GetProperty("deployment_type").GetString());
        }
        finally { File.Delete(policy); }
    }

    [Fact]
    public async Task CatalogAutoRequiresRemainingQuotaIncludingReservations()
    {
        await Seed();
        var job = await Start(chat);
        await using var app = await CatalogApp();
        using var client = await InboxClient(app, actor);
        async Task<bool> Auto() => (await CatalogResponse(await client.GetAsync("models"))).GetProperty("auto_available").GetBoolean();
        Assert.True(await Auto());
        await Quota.ReserveAsync(job.RequestId, job.ExecutionId, model, new(80, 20), default);
        Assert.False(await Auto());
        await Finish.FinishAsync(job.RequestId, job.ExecutionId, new("failed", ErrorCode: "ERROR"), default);
        Assert.True(await Auto());
    }
}
