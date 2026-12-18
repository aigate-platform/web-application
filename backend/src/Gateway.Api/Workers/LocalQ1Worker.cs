using Gateway.Api.Services.Generation;
using StackExchange.Redis;

namespace Gateway.Api.Workers;

internal sealed record LocalQ1Options(string Mode, string ConnectionString);

internal sealed class LocalQ1Worker(LocalQ1Options options, IServiceScopeFactory scopes,
    ILogger<LocalQ1Worker> logger) : BackgroundService
{
    private readonly string consumer = $"local-q1-{Guid.NewGuid():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogWarning("Local Q1 stub enabled in {Mode} mode. Use only isolated development data.", options.Mode);
        var config = ConfigurationOptions.Parse(options.ConnectionString);
        config.AbortOnConnectFail = false;
        config.BacklogPolicy = BacklogPolicy.FailFast;
        using var connection = await ConnectionMultiplexer.ConnectAsync(config);
        var redis = connection.GetDatabase(0);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await ReadOneAsync(redis, stoppingToken))
                    await Task.Delay(250, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                // No replay or ACK on uncertain state. The watchdog and cleanup own pending jobs.
                logger.LogError("Local Q1 processing failed: {Type}", ex.GetType().Name);
                await Task.Delay(1000, stoppingToken);
            }
        }
    }

    internal async Task<bool> ReadOneAsync(IDatabase redis, CancellationToken ct)
    {
        var entries = await redis.StreamReadGroupAsync(GenerationCleanup.Stream, GenerationCleanup.Group, consumer, ">", 1);
        if (entries.Length == 0) return false;
        var entry = entries[0];
        if (GenerationCleanup.Parse(entry) is not { } job)
        {
            logger.LogWarning("Discarding invalid Q1 transport entry");
            await GenerationCleanup.AcknowledgeAsync(redis, entry.Id);
            return true;
        }

        if (job.Deadline <= DateTime.UtcNow) return true;
        await using var scope = scopes.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<LocalQ1Handler>();
        try
        {
            if (await handler.RunAsync(job.RequestId, job.Deadline, consumer, ct))
                await GenerationCleanup.AcknowledgeAsync(redis, entry.Id);
        }
        catch (GenerationConflictException)
        {
            // A rejected claim may mean another consumer is still processing the request.
            logger.LogWarning("Local Q1 state conflict. Leaving entry for cleanup.");
        }
        return true;
    }
}
