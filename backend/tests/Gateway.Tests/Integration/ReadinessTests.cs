using System.Net;
using DotNet.Testcontainers.Builders;
using Gateway.Api.Controllers;
using Gateway.Api.Extensions;
using Gateway.Api.Services.Generation;
using Gateway.Api.Services.Settings;
using Gateway.Api.Workers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class ReadinessTests(PostgresFixture pg) : IClassFixture<PostgresFixture>
{
    private static readonly IPAddress Monitor = IPAddress.Parse("192.0.2.17");

    private async Task<WebApplication> StartAsync(string? publisher, string? cleanup)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Redis:ConnectionString"] = publisher;
        builder.Configuration["Redis:CleanupConnectionString"] = cleanup;
        builder.Configuration["Metrics:AllowedPeer"] = Monitor.ToString();
        builder.Services.AddGatewayApi();
        builder.Services.AddQueueInfrastructure();
        builder.Services.AddScoped(_ => pg.OpenContext());
        builder.Services.AddControllers().AddApplicationPart(typeof(HealthController).Assembly);
        var app = builder.Build();
        // Simulate the transport in TestServer only. Host and Forwarded headers are deliberately untrusted.
        app.Use(async (context, next) =>
        {
            context.Connection.LocalPort = context.Request.Headers.ContainsKey("Test-Scrape") ? 9101 : 8080;
            context.Connection.RemoteIpAddress = context.Request.Headers.ContainsKey("Test-Monitor")
                ? Monitor : IPAddress.Loopback;
            await next(context);
        });
        app.UseGatewayMonitoring();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }

    [Fact]
    public async Task MissingRedisDoesNotDisableLivenessOrExposeBusinessRoutesToPrometheus()
    {
        await using var app = await StartAsync(null, null);
        using var api = app.GetTestClient();
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await api.GetAsync("/health/ready")).StatusCode);
        api.DefaultRequestHeaders.Host = "localhost:9101";
        api.DefaultRequestHeaders.Add("X-Forwarded-For", Monitor.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync("/metrics")).StatusCode);
        api.DefaultRequestHeaders.Add("Test-Scrape", "true");
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync("/metrics")).StatusCode);
        api.DefaultRequestHeaders.Add("Test-Monitor", "true");
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.PostAsync("/metrics", null)).StatusCode);
        var text = await api.GetStringAsync("/metrics");
        Assert.Contains("gateway_redis_up 0", text);
        Assert.Contains("gateway_backend_ready 0", text);
    }

    [Fact]
    public async Task ReadinessChecksBothRedisRolesAndNeverReplaysOrLeaksWork()
    {
        await using var container = new ContainerBuilder("redis:7.4-alpine")
            .WithPortBinding(6379, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(6379)).Build();
        await container.StartAsync();
        var address = $"{container.Hostname}:{container.GetMappedPublicPort(6379)}";
        using var redis = await ConnectionMultiplexer.ConnectAsync(address);
        var db = redis.GetDatabase();
        var secret = Guid.NewGuid().ToString("N");
        const string q1 = "jobs:generation", q3 = "jobs:indexing", group = "routing-workers";
        const string acl = "~jobs:generation ~jobs:indexing +ping +xinfo|groups";
        async Task Configure(string name, string actions) =>
            await db.ExecuteAsync("ACL", new object[] { "SETUSER", name, "reset", "on", ">" + secret }
                .Concat(($"{acl} {actions}").Split(' ')).ToArray());
        await Configure("publisher", "+eval +xlen +xadd");
        await Configure("cleanup", "+eval +xrange +xpending +xack +xdel");
        string Credentials(string name) => $"{address},user={name},password={secret}";
        await using var app = await StartAsync(Credentials("publisher"), Credentials("cleanup"));
        using var api = app.GetTestClient();
        using var monitor = app.GetTestClient();
        monitor.DefaultRequestHeaders.Add("Test-Scrape", "true");
        monitor.DefaultRequestHeaders.Add("Test-Monitor", "true");
        async Task Ready(bool expected)
        {
            using var response = await api.GetAsync("/health/ready");
            Assert.Equal(expected ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(expected ? "Healthy" : "Unhealthy", await response.Content.ReadAsStringAsync());
        }

        await using var context = pg.OpenContext();
        await new SettingsInitializer(context).InitializeAsync(default);
        await Ready(false);
        Assert.False(await db.KeyExistsAsync(q1));
        var bootstrap = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "bootstrap-queue.lua"));
        await db.ScriptEvaluateAsync(bootstrap, [q1], [group]);
        await Ready(false);
        await db.ScriptEvaluateAsync(bootstrap, [q3], ["ml-workers"]);
        await Ready(true);
        await db.ExecuteAsync("ACL", "SETUSER", "cleanup", "-xpending");
        await Ready(false);
        await db.ExecuteAsync("ACL", "SETUSER", "cleanup", "+xpending");
        await Ready(true);
        await db.StreamCreateConsumerGroupAsync(q3, "extra-group", "0-0");
        await Ready(false);
        await db.StreamDeleteConsumerGroupAsync(q3, "extra-group");
        await Ready(true);
        var publisher = app.Services.GetRequiredService<IGenerationQueue>();
        var id = Guid.NewGuid();
        Assert.Equal(PublishOutcome.Published, await publisher.PublishAsync(id, DateTime.UtcNow.AddMinutes(10)));
        var delivered = Assert.Single(await db.StreamReadGroupAsync(q1, group, "test-reader", ">", 1));
        await db.ScriptEvaluateAsync(bootstrap, [q1], [group]);
        Assert.Equal(1, (await db.StreamPendingAsync(q1, group)).PendingMessageCount);
        api.DefaultRequestHeaders.Add("Authorization", $"Bearer {secret}");
        await api.GetAsync($"/api/v1/missing/{id}?canary={secret}");
        await api.GetAsync($"/internal/v1/missing/{id}");
        using var response = await monitor.GetAsync("/metrics");
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("gateway_redis_up 1", text);
        Assert.Contains("gateway_backend_ready 1", text);
        Assert.Contains("gateway_queue_entries{queue=\"generation\"} 1", text);
        Assert.Contains("gateway_queue_pending{queue=\"generation\"} 1", text);
        Assert.Contains("gateway_queue_publish_total{queue=\"generation\",result=\"published\"} 1", text);
        Assert.Contains("gateway_http_requests_total{api=\"public\",status=\"4xx\"} 1", text);
        Assert.Contains("gateway_http_request_duration_seconds_count{api=\"internal\"} 1", text);
        foreach (var value in new[] { id.ToString(), secret, "canary", "missing", "test-reader", address })
            Assert.DoesNotContain(value, text);
        await db.StreamDeleteConsumerGroupAsync(q1, group);
        await Ready(false);
        Assert.Equal(PublishOutcome.Rejected, await publisher.PublishAsync(id, DateTime.UtcNow.AddMinutes(10)));
        await Assert.ThrowsAsync<RedisServerException>(() => db.ScriptEvaluateAsync(bootstrap, [q1], [group]));
        await Assert.ThrowsAsync<RedisServerException>(() => GenerationCleanup.AcknowledgeAsync(db, delivered.Id));
        Assert.Empty(await db.StreamGroupInfoAsync(q1));
        Assert.Equal(1, await db.StreamLengthAsync(q1));
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/health/live")).StatusCode);
    }
}
