using System.Text.Json;
using StackExchange.Redis;

namespace Gateway.Api.Services.Generation;

public enum PublishOutcome { Published, Rejected, Unknown }
public interface IGenerationQueue
{
    Task<PublishOutcome> PublishAsync(Guid requestId, DateTime deadline);
}

internal sealed class GenerationQueue(IConfiguration config) : IGenerationQueue, IDisposable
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
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { request_id = requestId, deadline_at = deadline });
        try
        {
            if (connection.Value is not { IsConnected: true } redis) return PublishOutcome.Rejected;
            await redis.GetDatabase(0).ScriptEvaluateAsync(Script, ["jobs:generation"], [payload]);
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
