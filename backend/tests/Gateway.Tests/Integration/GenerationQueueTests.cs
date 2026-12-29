using System.Text.Json;
using Gateway.Api.Health;
using DotNet.Testcontainers.Builders;
using Gateway.Api.Services.Generation;
using Microsoft.Extensions.Configuration;
using StackExchange.Redis;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class GenerationQueueTests(PostgresFixture pg) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task ScriptRequiresExistingStreamLimitsLengthAndOnlySendsIdAndDeadline()
    {
        await using var container = new ContainerBuilder("redis:7.4-alpine")
            .WithPortBinding(6379, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(6379)).Build();
        await container.StartAsync();
        var address = $"{container.Hostname}:{container.GetMappedPublicPort(6379)}";
        var config = new ConfigurationManager { ["Redis:ConnectionString"] = address };
        await using var connections = new QueueConnections(config);
        var queue = new GenerationQueue(connections, new GatewayMetrics());
        using var redis = await ConnectionMultiplexer.ConnectAsync(address);
        var db = redis.GetDatabase();
        var deadline = DateTime.UtcNow.AddMinutes(10);
        var id = Guid.NewGuid();
        Assert.Equal(PublishOutcome.Rejected, await queue.PublishAsync(id, deadline));
        await db.StreamCreateConsumerGroupAsync("jobs:generation", "routing-workers", "0-0", true);
        Assert.Equal(PublishOutcome.Published, await queue.PublishAsync(id, deadline));
        var entry = Assert.Single(await db.StreamRangeAsync("jobs:generation"));
        var field = Assert.Single(entry.Values);
        Assert.Equal("payload", field.Name.ToString());
        using var json = JsonDocument.Parse(field.Value.ToString());
        Assert.Equal(2, json.RootElement.EnumerateObject().Count());
        Assert.Equal(id, json.RootElement.GetProperty("request_id").GetGuid());
        Assert.Equal(deadline, json.RootElement.GetProperty("deadline_at").GetDateTime());
        for (var i = 1; i < 64; i++)
            Assert.Equal(PublishOutcome.Published, await queue.PublishAsync(Guid.NewGuid(), deadline));
        Assert.Equal(PublishOutcome.Rejected, await queue.PublishAsync(Guid.NewGuid(), deadline));
        Assert.Equal(64, await db.StreamLengthAsync("jobs:generation"));
        var pending = await db.StreamReadGroupAsync("jobs:generation", "routing-workers", "worker", ">", 2);
        await db.StreamDeleteAsync("jobs:generation", [pending[0].Id]);
        await using var context = pg.OpenContext();
        await Gateway.Api.Workers.GenerationCleanup.SweepAsync(db, context, default);
        await db.StreamCreateConsumerGroupAsync("jobs:indexing", "ml-workers", "0-0", true);
        Assert.Equal(PublishOutcome.Published, await queue.PublishAsync(new IndexJob(Guid.NewGuid(), "message", id, "v1", deadline)));
        await db.StreamAddAsync("jobs:indexing", "payload", """{"source_kind":"file","source_id":"shared"}""");
        using var payload = JsonDocument.Parse((await db.StreamRangeAsync("jobs:indexing"))[0].Values[0].Value.ToString());
        Assert.Equal(5, payload.RootElement.EnumerateObject().Count());
        Assert.Equal(id, payload.RootElement.GetProperty("source_id").GetGuid());
        await Gateway.Api.Workers.GenerationCleanup.SweepIndexAsync(db, context, default);
        Assert.Contains("shared", Assert.Single(await db.StreamRangeAsync("jobs:indexing")).Values[0].Value.ToString());
        Assert.Equal(0, await db.StreamLengthAsync("jobs:generation"));
        Assert.Equal(0, (await db.StreamPendingAsync("jobs:generation", "routing-workers")).PendingMessageCount);
    }
}
