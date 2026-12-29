using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway.Api.Controllers.Api;
using Gateway.Api.Extensions;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Gateway.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class ProxyTests
{
    private sealed class Peer(Func<HttpRequestMessage, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.True(Guid.TryParse(request.Headers.GetValues("X-Trace-Id").Single(), out _));
            return reply(request);
        }
    }

    internal static async Task RunAsync(Func<HttpRequestMessage, Task<HttpResponseMessage>> reply,
        Func<FileServiceClient, DlpServiceClient, Task> test)
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "test-only");
            var config = new ConfigurationManager
            {
                ["FILE_BASE_URL"] = "https://file.test", ["FILE_SERVICE_TOKEN_FILE"] = path,
                ["DLP_BASE_URL"] = "https://dlp.test", ["DLP_SERVICE_TOKEN_FILE"] = path
            };
            using var http = new HttpClient(new Peer(reply));
            await test(new(http, config), new(http, config));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task SwaggerAndAnonymousAccess()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development", ApplicationName = typeof(FilesController).Assembly.GetName().Name
        });
        builder.Logging.ClearProviders();
        builder.WebHost.UseTestServer();
        builder.Configuration["Session:PublicOrigin"] = "https://ui.test";
        builder.Services.AddGatewayApi();
        builder.Services.AddScoped(_ => new Gateway.DataAccess.Contexts.GatewayDbContext(
            new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<Gateway.DataAccess.Contexts.GatewayDbContext>().Options));
        builder.Services.AddGatewaySessions(builder.Configuration);
        await using var app = builder.Build();
        app.UseSwagger();
        app.UseGatewaySessions();
        app.MapControllers();
        await app.StartAsync();
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri("https://ui.test/");
        var swagger = await client.GetStringAsync("swagger/v1/swagger.json");
        Assert.Contains("/api/v1/admin/audit", swagger);
        Assert.Contains("/api/v1/files", swagger);
        foreach (var route in new[] { "files", "skills", "knowledge", "admin/dlp/rules", "admin/audit",
            $"security/incidents/{Guid.NewGuid()}/context" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/v1/" + route)).StatusCode);
    }

    [Fact]
    public async Task BrowserMetadataBlob()
    {
        const string json = """{"chat_id":"01234567-89ab-cdef-0123-456789abcdef"}""";
        using var source = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        var parts = new FormFileCollection
        {
            new FormFile(Stream.Null, 0, 0, "file", "demo.txt"),
            new FormFile(source, 0, source.Length, "metadata", "blob")
                { Headers = new HeaderDictionary(), ContentType = "application/json" }
        };
        var form = new FormCollection(null, parts);
        Assert.Equal(json, await FilesController.ReadMetadataAsync(form, null, default));
        await Assert.ThrowsAsync<PeerException>(() => FilesController.ReadMetadataAsync(form, "{}", default));
    }

    [Fact]
    public Task MultipartAndSafeProjection()
    {
        var actor = Guid.NewGuid();
        var chat = Guid.NewGuid();
        var file = Guid.NewGuid();
        return RunAsync(async request =>
        {
            Assert.Equal("/internal/v1/files", request.RequestUri!.AbsolutePath);
            Assert.Equal(actor.ToString(), request.Headers.GetValues("X-Actor-Id").Single());
            var parts = Assert.IsType<MultipartFormDataContent>(request.Content).ToArray();
            using var json = JsonDocument.Parse(await parts[0].ReadAsStringAsync());
            Assert.Equal(actor, json.RootElement.GetProperty("actor_id").GetGuid());
            Assert.Equal(chat, json.RootElement.GetProperty("scope").GetProperty("chat_id").GetGuid());
            Assert.Equal("hello", await parts[1].ReadAsStringAsync());
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = JsonContent.Create(new { file_id = file, filename = "demo.txt", media_type = "text/plain",
                    size_bytes = 5, text_status = "ready", index_status = "indexed", private_path = "hidden",
                    error_message = "hidden", scope = new { kind = "personal", chat_id = chat } })
            };
        }, async (files, _) =>
        {
            using var stream = new MemoryStream("hello"u8.ToArray());
            var form = new FormFile(stream, 0, stream.Length, "file", "demo.txt")
                { Headers = new HeaderDictionary(), ContentType = "text/plain" };
            var card = (await files.UploadAsync(form, actor, new("personal", chat), default)).Check(file);
            Assert.DoesNotContain("hidden", JsonSerializer.Serialize(card));
            Assert.Throws<PeerException>(() => card.Check(Guid.NewGuid()));
        });
    }

    [Fact]
    public Task UntrustedPreviewIsAttachment() => RunAsync(request => Task.FromResult(new HttpResponseMessage
    {
        Content = new StringContent("<html>", System.Text.Encoding.UTF8, "text/html")
    }), async (files, _) =>
    {
        var context = new DefaultHttpContext();
        var result = Assert.IsType<FileStreamResult>(await files.StreamAsync(context, "files/f/preview",
            Guid.NewGuid(), true, default));
        await using var stream = result.FileStream;
        Assert.Equal("application/octet-stream", result.ContentType);
        Assert.Equal("download", result.FileDownloadName);
    });

    [Fact]
    public Task DependencyErrorsAreSanitized() => RunAsync(request =>
    {
        if (request.RequestUri!.Host == "dlp.test") throw new TaskCanceledException();
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("private") });
    }, async (files, dlp) =>
    {
        var denied = await Assert.ThrowsAsync<PeerException>(() =>
            files.ReadAsync<FilePage>(HttpMethod.Get, "files", Guid.NewGuid(), null, default));
        Assert.Equal(403, denied.Status);
        Assert.DoesNotContain("private", denied.Message);
        var timeout = await Assert.ThrowsAsync<PeerException>(() =>
            dlp.ReadAsync<Catalog<Rule>>(HttpMethod.Get, "dlp/rules", null, null, default));
        Assert.Equal(504, timeout.Status);
    });

    [Fact]
    public void RestrictedFields()
    {
        static JsonElement Body(string text) => JsonSerializer.Deserialize<JsonElement>(text);
        Assert.Throws<PeerException>(() => CatalogInput.Validate(Body("""{"actor_id":"other"}"""), false, false));
        Assert.Throws<PeerException>(() => CatalogInput.Validate(Body("""{"enabled":true}"""), true, true));
        Assert.Throws<PeerException>(() => CatalogInput.Validate(Body("{}"), false, false));
        CatalogInput.Validate(Body("""{"definition":{}}"""), true, true);
        Assert.Equal("failure", AuditController.Outcome("""{"outcome":"failure","private":"x"}"""));
    }
}

public sealed partial class GenerationTests
{
    [Fact]
    public async Task RevokeBeforeFileWorkerRuns()
    {
        await Seed();
        var user = await LifecycleActorAsync(actor);
        var file = Guid.NewGuid();
        await using var db = pg.OpenContext();
        await ProxyTests.RunAsync(request =>
        {
            Assert.Equal($"/internal/v1/files/{file}", request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { file_id = file, filename = "note.txt", size_bytes = 2,
                    media_type = "text/plain", text_status = "ready", index_status = "indexed",
                    scope = new { kind = "personal", chat_id = chat } })
            });
        }, async (client, _) =>
        {
            var access = new FileAccessService(db, user, new ChatRepository(db), client,
                new JournalReader(db, user), new SessionRepository(db), TimeProvider.System);
            await access.DeleteAsync(file, false, default);
            var denied = await Assert.ThrowsAsync<PeerException>(() => access.MetadataAsync(file, false, default));
            Assert.Equal(404, denied.Status);
            Assert.True(await db.FileAccessRevocations.AnyAsync(r => r.FileId == file && r.ChatId == null));
            Assert.True(await db.LifecycleOperations.AnyAsync(o => o.TargetId == file && o.Action == "hide"));
            Assert.True(await db.AuditEvents.AnyAsync(a => a.Action == "file.delete" && a.TargetId == file.ToString()));
        });
    }

    [Fact]
    public async Task ModeratorReadsLinkedContextUntilExpiry()
    {
        await Seed();
        var claim = await Start(chat);
        var incident = (await StoreCheck(claim, ValidCheck("first"))).NewIncidentId;
        Assert.NotNull(incident);
        await using var app = await JournalApp();
        using var mod = await JournalClient(app, "moderator");
        var route = $"security/incidents/{incident}";
        var response = await CatalogResponse(await mod.GetAsync(route + "/context"));
        var item = Assert.Single(response.GetProperty("items").EnumerateArray());
        Assert.Equal("not_sent", item.GetProperty("delivery").GetString());
        Assert.Equal("MASKED_DATA", Assert.Single(item.GetProperty("fragments").EnumerateArray()).GetProperty("text").GetString());
        await CatalogResponse(await mod.GetAsync($"admin/requests/{claim.RequestId}/context"), HttpStatusCode.Forbidden);
        await CatalogResponse(await mod.GetAsync(route + $"/files/{Guid.NewGuid()}/download"), HttpStatusCode.NotFound);
        await using var db = pg.OpenContext();
        Assert.True(await db.AuditEvents.AnyAsync(
            a => a.TargetId == claim.RequestId.ToString() && a.Action == "investigation.context"));
        var payload = db.RequestPayloads.Single(p => p.RequestId == claim.RequestId);
        payload.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();
        await CatalogResponse(await mod.GetAsync(route + "/context"), HttpStatusCode.Gone);
    }

    [Fact]
    public async Task AuditAndInvestigationRoles()
    {
        await Seed();
        await using var app = await CatalogApp();
        using var member = await InboxClient(app, actor);
        using var admin = await InboxClient(app, await QuotaAdmin());
        await CatalogResponse(await member.GetAsync("admin/audit"), HttpStatusCode.Forbidden);
        await CatalogResponse(await member.GetAsync("admin/dlp/rules"), HttpStatusCode.Forbidden);
        await CatalogResponse(await member.GetAsync($"security/incidents/{chat}/context"), HttpStatusCode.Forbidden);
        await CatalogResponse(await admin.GetAsync($"admin/chats/{chat}/messages"));
        var events = await CatalogResponse(await admin.GetAsync($"admin/audit?action=investigation.messages&target_id={chat}"));
        var item = Assert.Single(events.GetProperty("items").EnumerateArray());
        Assert.Equal("success", item.GetProperty("outcome").GetString());
        Assert.False(item.TryGetProperty("safe_details", out _));
        await CatalogResponse(await admin.GetAsync($"security/incidents/{Guid.NewGuid()}/files"), HttpStatusCode.NotFound);
    }
}
