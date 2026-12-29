using Gateway.Api.Services.Generation;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace Gateway.Api.Health;

internal sealed class RedisHealthCheck(QueueConnections connections, GatewayMetrics metrics) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await Task.WhenAll(CheckAsync(connections.Publisher, true), CheckAsync(connections.Cleanup, false))
                .WaitAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or IOException or
            InvalidOperationException or ArgumentException or FormatException or OperationCanceledException)
        {
            // Never put connection strings or Redis error details into diagnostics or HTTP responses.
            return HealthCheckResult.Unhealthy();
        }
    }

    private async Task CheckAsync(Task<ConnectionMultiplexer?> connection, bool publishing)
    {
        var redis = await connection ?? throw new InvalidOperationException();
        var db = redis.GetDatabase(0);
        await db.PingAsync();
        await Task.WhenAll(Inspect("jobs:generation", "routing-workers", "generation"),
            Inspect("jobs:indexing", "ml-workers", "indexing"));

        async Task Inspect(string stream, string group, string label)
        {
            var groups = await db.StreamGroupInfoAsync(stream);
            if (groups.Length != 1 || groups[0].Name != group) throw new InvalidOperationException();
            if (publishing)
                metrics.ObserveQueue(label, await db.StreamLengthAsync(stream), groups[0]);
            else
                await db.StreamPendingAsync(stream, group);
        }
    }
}
