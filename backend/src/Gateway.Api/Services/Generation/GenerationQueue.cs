using System.Text.Json;
using StackExchange.Redis;

namespace Gateway.Api.Services.Generation;

public enum PublishOutcome { Published, Rejected, Unknown }
public interface IGenerationQueue
{
    Task<PublishOutcome> PublishAsync(Guid requestId, DateTime deadline);
}

internal sealed class GenerationQueue(IConfiguration config) : IGenerationQueue, IIndexQueue, IDisposable
{
    private readonly Lazy<ConnectionMultiplexer?> connection = new(() =>
    {
        var address = config["Redis:ConnectionString"];
        if (string.IsNullOrWhiteSpace(address)) return null;
        var options = ConfigurationOptions.Parse(address);
        options.AbortOnConnectFail = false;
        options.BacklogPolicy = BacklogPolicy.FailFast;
        options.ConnectRetry = 0;
        options.ConnectTimeout = 3000;
        return ConnectionMultiplexer.Connect(options);
    });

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
        try
        {
            if (connection.Value is not { IsConnected: true } redis) return PublishOutcome.Rejected;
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

    public void Dispose()
    {
        if (connection.IsValueCreated) connection.Value?.Dispose();
    }
}
