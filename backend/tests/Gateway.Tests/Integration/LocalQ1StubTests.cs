using DotNet.Testcontainers.Builders;
using Gateway.Api.Contracts;
using Gateway.Api.Extensions;
using Gateway.Api.Services;
using Gateway.Api.Services.Generation;
using Gateway.Api.Workers;
using Gateway.DataAccess.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    [Fact]
    public void LocalQ1StubRequiresExplicitDevelopmentModeAndConnection()
    {
        var config = new ConfigurationManager();
        var services = new ServiceCollection();
        services.AddLocalQ1Stub(config, true);
        config["Q1Stub:Mode"] = "off";
        services.AddLocalQ1Stub(config, false);
        Assert.Empty(services);
        config["Q1Stub:Mode"] = "success";
        Assert.Throws<InvalidOperationException>(() => services.AddLocalQ1Stub(config, true));
        config["Q1Stub:ConnectionString"] = "localhost";
        Assert.Throws<InvalidOperationException>(() => services.AddLocalQ1Stub(config, false));
        config["Q1Stub:Mode"] = "typo";
        Assert.Throws<InvalidOperationException>(() => services.AddLocalQ1Stub(config, true));
    }

    [Theory]
    [InlineData("success", null)]
    [InlineData("error", "MODEL_ERROR")]
    [InlineData("timeout", "DEADLINE_EXCEEDED")]
    public async Task LocalQ1StubRunsThroughRedisAndFinalizesOnce(string mode, string? error)
    {
        await Seed();
        await using var container = new ContainerBuilder("redis:7.4-alpine")
            .WithPortBinding(6379, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(6379)).Build();
        await container.StartAsync();
        var address = $"{container.Hostname}:{container.GetMappedPublicPort(6379)}";
        var config = new ConfigurationManager
        {
            ["Redis:ConnectionString"] = address,
            ["Q1Stub:ConnectionString"] = address,
            ["Q1Stub:Mode"] = mode
        };
        using var connection = await ConnectionMultiplexer.ConnectAsync(address);
        var redis = connection.GetDatabase();
        const string stream = "jobs:generation", group = "routing-workers";
        await redis.StreamCreateConsumerGroupAsync(stream, group, "0-0", true);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<IDbContextFactory<GatewayDbContext>>(factory);
        services.AddGeneration(config);
        services.AddSingleton(keys);
        services.AddSingleton(cipher);
        services.AddSingleton<IFileBinding>(binding);
        services.AddLocalQ1Stub(config, true);
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        var worker = provider.GetServices<IHostedService>().OfType<LocalQ1Worker>().Single();
        await using var scope = provider.CreateAsyncScope();
        var api = scope.ServiceProvider.GetRequiredService<GenerationService>();
        var input = mode == "success" ? Text with { Model = new("auto") } : Text;
        var accepted = Assert.IsType<ServiceResult<AcceptedMessage>.Success>(
            await api.AcceptAsync(actor, chat, "local-test", input, default)).Value;
        var id = accepted.RequestId;
        var viewer = await LifecycleActorAsync(actor);
        async Task<RequestState> State() => Assert.IsType<ServiceResult<RequestState>.Success>(
            await api.GetAsync(viewer, id, default)).Value;

        await using var db = pg.OpenContext();
        var deadline = await db.Requests.Where(r => r.Id == id).Select(r => r.DeadlineAt).SingleAsync();
        if (mode == "success")
        {
            // Exercise the hosted loop with both a valid and a malformed entry.
            await redis.StreamAddAsync(stream, "payload", "bad-json");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await worker.StartAsync(timeout.Token);
            try
            {
                while (await redis.StreamLengthAsync(stream) != 0)
                    await Task.Delay(50, timeout.Token);
            }
            finally { await worker.StopAsync(default); }
        }
        else
        {
            Assert.True(await worker.ReadOneAsync(redis, default));
            Assert.False(await worker.ReadOneAsync(redis, default));
        }
        if (mode == "timeout")
        {
            Assert.Equal("generating", (await State()).Status);
            Assert.Equal("active", await db.QuotaReservations.Where(r => r.RequestId == id).Select(r => r.State).SingleAsync());
            await GenerationCleanup.SweepAsync(redis, db, default);
            Assert.Equal(1, (await redis.StreamPendingAsync(stream, group)).PendingMessageCount);
            // Advance just the isolated test row, leaving the normal 600-second deadline unchanged in the app.
            await db.Requests.Where(r => r.Id == id).ExecuteUpdateAsync(set =>
                set.SetProperty(r => r.DeadlineAt, DateTime.UtcNow.AddSeconds(-1)));
            Assert.Equal(1, await Finish.SweepAsync(default));
            await GenerationCleanup.SweepAsync(redis, db, default);
        }
        Assert.Equal(0, await redis.StreamLengthAsync(stream));
        Assert.Equal(0, (await redis.StreamPendingAsync(stream, group)).PendingMessageCount);

        // A duplicate stream entry cannot start a second execution, answer or charge.
        var publisher = provider.GetRequiredService<IGenerationQueue>();
        Assert.Equal(PublishOutcome.Published, await publisher.PublishAsync(id, deadline));
        Assert.True(await worker.ReadOneAsync(redis, default));
        Assert.Equal(1, (await redis.StreamPendingAsync(stream, group)).PendingMessageCount);
        await GenerationCleanup.SweepAsync(redis, db, default);
        Assert.Equal(0, await redis.StreamLengthAsync(stream));
        var state = await State();
        Assert.Equal(error == null ? "completed" : "failed", state.Status);
        Assert.Equal(error, state.Error?.Code);
        if (error == null)
        {
            Assert.Contains("Тестовый ответ Q1", state.Answer!.Text);
            Assert.Equal(new GenerationUsage(3, 5, "estimated"), state.Usage);
        }
        else Assert.Null(state.Answer);
        var receipt = await db.RequestAccounting.SingleAsync(a => a.RequestId == id);
        Assert.Equal(error == null ? 8 : 0, receipt.ChargedTokens);
        Assert.Equal(model, receipt.ModelId);
        Assert.Equal(error == null ? 2 : 1, await db.Messages.CountAsync(m => m.RequestId == id));
        Assert.Equal(error == null ? "settled" : "released",
            await db.QuotaReservations.Where(r => r.RequestId == id).Select(r => r.State).SingleAsync());
        var buckets = await db.QuotaBuckets.Where(b => b.UserId == actor && b.ModelId == model).ToArrayAsync();
        Assert.Equal(3, buckets.Length);
        Assert.All(buckets, bucket =>
        {
            Assert.Equal(0, bucket.ReservedTokens);
            Assert.Equal(receipt.ChargedTokens, bucket.UsedTokens);
        });
    }
}
