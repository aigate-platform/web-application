using System.Text.Json;
using StackExchange.Redis;
using Gateway.Api.Health;

namespace Gateway.Api.Services.Generation;

public enum PublishOutcome { Published, Rejected, Unknown }
public interface IGenerationQueue
{
    Task<PublishOutcome> PublishAsync(Guid requestId, DateTime deadline);
}

internal sealed class GenerationQueue(QueueConnections connections, GatewayMetrics metrics) : IGenerationQueue, IIndexQueue
{
    private static readonly string Script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Redis", "publish.lua"));

    public async Task<PublishOutcome> PublishAsync(Guid requestId, DateTime deadline)
    {
        return await PublishAsync("jobs:generation", JsonSerializer.SerializeToUtf8Bytes(new { request_id = requestId, deadline_at = deadline }));
    }

    public Task<PublishOutcome> PublishAsync(IndexJob job) =>
        PublishAsync("jobs:indexing", JsonSerializer.SerializeToUtf8Bytes(new { job_id = job.JobId,
            source_kind = job.SourceKind, source_id = job.SourceId, version = job.Version, deadline_at = job.DeadlineAt }));

    private async Task<PublishOutcome> PublishAsync(string stream, byte[] payload)
    {
        var outcome = await TryPublishAsync(stream, payload);
        metrics.ObservePublish(stream == "jobs:generation", outcome);
        return outcome;
    }

    private async Task<PublishOutcome> TryPublishAsync(string stream, byte[] payload)
    {
        try
        {
            if (await connections.Publisher is not { IsConnected: true } redis) return PublishOutcome.Rejected;
            await redis.GetDatabase(0).ScriptEvaluateAsync(Script, [stream], [payload]);
            return PublishOutcome.Published;
        }
        catch (RedisServerException)
        {
            return PublishOutcome.Rejected;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or IOException)
        {
            // An acknowledged write may have lost its reply. Never republish automatically.
            return PublishOutcome.Unknown;
        }
    }
}
