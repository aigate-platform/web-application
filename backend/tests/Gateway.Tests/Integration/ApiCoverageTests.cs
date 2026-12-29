using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway.Api.Controllers;
using Gateway.Api.Extensions;
using Gateway.Api.Services.Generation;
using Gateway.Api.Services;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Gateway.Tests.Integration;

// Route inventory only. Business rules and HTTP response contracts have their own tests.
public sealed class ApiCoverageTests
{
    private sealed record Operation(string Direction, string Spec, string Method, string Path, string Id)
    {
        public string Route => $"{Method} {(Spec == "public-api.yaml" ? "/api/v1" : "")}{Path}";
    }

    private static string Docs()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "docs", "api", "operations.json")))
                return Path.Combine(dir.FullName, "docs");
        throw new DirectoryNotFoundException("Run the inventory checks inside the repository.");
    }

    private static Dictionary<Operation, string> Inventory() =>
        File.ReadLines(Path.Combine(Docs(), "qa", "LK-36", "api-operations.tsv")).Skip(1)
            .Select(line => line.Split('\t'))
            .ToDictionary(f => new Operation(f[0], f[1], f[2], f[3], f[4]), f => f[5]);

    private static Operation[] Registry(Stream stream, bool ui = false)
    {
        using var json = JsonDocument.Parse(stream);
        return json.RootElement.EnumerateArray().Select(row =>
        {
            string Field(string name) => row.GetProperty(name).GetString()!;
            // Public API operations consumed by the UI are provided by Backend.
            return new Operation(ui ? "provide" : Field("direction"), Field("spec"), Field("method"),
                Field("path"), Field("operation_id"));
        }).ToArray();
    }

    [Fact]
    public void InventoryIncludesOriginalBackendAndCurrentPublicContracts()
    {
        using var zip = ZipFile.OpenRead(Directory.GetFiles(Path.Combine(Docs(), "reference"), "*микросервисы.zip").Single());
        using var original = zip.Entries.Single(e =>
            e.FullName.EndsWith("/C-02_Backend_API/fixtures/operations.json", StringComparison.Ordinal)).Open();
        using var current = File.OpenRead(Path.Combine(Docs(), "api", "operations.json"));
        var backend = Registry(original);
        var ui = Registry(current, ui: true);
        var inventory = Inventory();
        Assert.Empty(backend.Where(o => o.Spec == "public-api.yaml").Except(ui));
        Assert.Distinct(ui.Select(o => o.Route));
        var expected = backend.Union(ui).ToArray();
        Assert.Empty(expected.Except(inventory.Keys));
        Assert.Empty(inventory.Keys.Except(expected));
        Assert.All(inventory.Where(p => p.Key.Direction == "provide"),
            p => Assert.True(p.Value is "mvc" or "missing", p.Key.Route));
    }

    [Fact]
    public async Task MvcStillExposesEveryPreviouslyImplementedRoute()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(HealthController).Assembly.GetName().Name
        });
        builder.Services.AddDataAccess(builder.Configuration);
        builder.Services.AddGatewayApi();
        await using var app = builder.Build();
        app.MapControllers();
        // MVC removes route constraints such as :guid but keeps parameter names and literal segments.
        var routes = app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items.SelectMany(group => group.Items)
            .Where(d => d.RelativePath?.StartsWith("api/v1/", StringComparison.Ordinal) == true ||
                        d.RelativePath?.StartsWith("internal/v1/", StringComparison.Ordinal) == true)
            .Select(d => $"{d.HttpMethod} /{d.RelativePath}").ToArray();
        var contract = Inventory().Where(p => p.Key.Direction == "provide").ToArray();
        Assert.Distinct(routes);
        Assert.Empty(contract.Where(p => p.Value == "mvc").Select(p => p.Key.Route).Except(routes));
        Assert.Empty(routes.Except(contract.Select(p => p.Key.Route)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OutboundRoutesFailClosedOnUnavailablePeerOrTimeout(bool timeout)
    {
        var token = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(token, "test-only");
            var config = new ConfigurationManager
            {
                ["FILE_BASE_URL"] = "https://file.test", ["FILE_SERVICE_TOKEN_FILE"] = token,
                ["DLP_BASE_URL"] = "https://dlp.test", ["DLP_SERVICE_TOKEN_FILE"] = token,
                ["ML_BASE_URL"] = "https://ml.test", ["ML_SERVICE_TOKEN_FILE"] = token
            };
            var actor = Guid.NewGuid();
            var chat = Guid.NewGuid();
            var id = Guid.NewGuid();
            var peer = new UnavailablePeer(actor, chat, timeout);
            using var http = new HttpClient(peer);
            var bind = new FileBinding(http, config);
            Assert.False(await bind.BindAsync(Guid.NewGuid(), actor, chat, new("personal", chat), [id], []));
            Assert.False(await bind.BindAsync(Guid.NewGuid(), actor, chat, new("personal", chat), [], [id]));
            Assert.Empty(await new SourceFileClient(http, config).ReadAsync(actor,
                [new(id, false), new(id, true)], default));
            var lifecycle = new LifecycleClient(http, config);
            var now = DateTime.UtcNow;
            var command = new LifecycleCommand(Guid.NewGuid(), "hide", "chat", chat, chat, null, now, now.AddDays(1));
            Assert.Null(await lifecycle.SendAsync(LifecycleParticipant.File, command, default));
            Assert.Null(await lifecycle.SendAsync(LifecycleParticipant.Ml, command, default));

            var files = new FileServiceClient(http, config);
            var dlp = new DlpServiceClient(http, config);
            async Task Unavailable(ServiceClient service, HttpMethod method, string path, Guid? user)
            {
                var error = await Assert.ThrowsAsync<PeerException>(() =>
                    service.ReadAsync<object>(method, path, user, null, default));
                Assert.Equal(timeout ? 504 : 503, error.Status);
            }
            foreach (var route in new[] { "files", "skills", "knowledge" })
            {
                await Unavailable(files, HttpMethod.Post, route, actor);
                await Unavailable(files, HttpMethod.Get, route, actor);
                if (route != "files") await Unavailable(files, HttpMethod.Delete, $"{route}/{id}", actor);
                if (route != "skills") await Unavailable(files, HttpMethod.Get, $"{route}/{id}/download", actor);
            }
            await Unavailable(files, HttpMethod.Get, $"files/{id}/preview", actor);
            await Unavailable(files, HttpMethod.Patch, $"skills/{id}", actor);
            await Unavailable(dlp, HttpMethod.Post, "dlp/rules", null);
            await Unavailable(dlp, HttpMethod.Get, "dlp/rules", null);
            await Unavailable(dlp, HttpMethod.Patch, $"dlp/rules/{id}", null);
            await Unavailable(dlp, HttpMethod.Delete, $"dlp/rules/{id}", null);

            var expected = Inventory().Where(p => p.Key.Direction == "consume" && p.Value != "missing")
                .Select(p => p.Key.Route.Replace("{id}", id.ToString(), StringComparison.Ordinal));
            Assert.Equal(expected.Order(), peer.Routes.Order());
        }
        finally { File.Delete(token); }
    }

    private sealed class UnavailablePeer(Guid actor, Guid chat, bool timeout) : HttpMessageHandler
    {
        internal ConcurrentBag<string> Routes { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!;
            Routes.Add($"{request.Method} {url.PathAndQuery}");
            var rules = url.AbsolutePath.StartsWith("/internal/v1/dlp/", StringComparison.Ordinal);
            Assert.Equal(rules ? "dlp.test" : url.AbsolutePath == "/internal/v1/index/lifecycle" ? "ml.test" : "file.test", url.Host);
            Assert.Equal("Bearer test-only", request.Headers.Authorization?.ToString());
            Assert.True(request.Headers.Contains("X-Trace-Id"));
            Assert.False(string.IsNullOrEmpty(request.Headers.GetValues("X-Trace-Id").Single()));
            if (rules) Assert.False(request.Headers.Contains("X-Actor-Id"));
            else if (request.Method == HttpMethod.Get || request.Content == null)
            {
                Assert.True(request.Headers.Contains("X-Actor-Id"));
                Assert.Equal(actor.ToString(), request.Headers.GetValues("X-Actor-Id").Single());
            }
            else
            {
                var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                if (url.AbsolutePath.EndsWith("/lifecycle", StringComparison.Ordinal))
                {
                    Assert.Single(body.EnumerateObject());
                    body = body.GetProperty("operation");
                    Assert.Equal("hide", body.GetProperty("action").GetString());
                    Assert.Equal(chat, body.GetProperty("target_id").GetGuid());
                }
                Assert.Equal(chat, body.GetProperty("chat_id").GetGuid());
            }
            if (timeout) throw new TaskCanceledException("Synthetic peer timeout.");
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }
    }
}
