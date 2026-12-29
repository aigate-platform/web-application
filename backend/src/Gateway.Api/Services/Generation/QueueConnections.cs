using StackExchange.Redis;

namespace Gateway.Api.Services.Generation;

// Readiness uses the same long-lived connections and ACLs as the publisher and the cleanup worker.
internal sealed class QueueConnections(IConfiguration config) : IAsyncDisposable
{
    private readonly Lazy<Task<ConnectionMultiplexer?>> publisher = new(() => Connect(config["Redis:ConnectionString"]));
    private readonly Lazy<Task<ConnectionMultiplexer?>> cleanup = new(() => Connect(config["Redis:CleanupConnectionString"]));

    internal Task<ConnectionMultiplexer?> Publisher => publisher.Value;
    internal Task<ConnectionMultiplexer?> Cleanup => cleanup.Value;

    private static async Task<ConnectionMultiplexer?> Connect(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        var options = ConfigurationOptions.Parse(address);
        // The C-02 ACL permits PING, not the client's default ECHO handshake or SCRIPT LOAD.
        // Keep publisher and cleanup on DB 0 of the standalone Redis 7 server.
        options.CommandMap = CommandMap.Create(new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "AUTH", "PING", "XINFO", "XLEN", "EVAL", "XRANGE", "XPENDING", "XACK", "XDEL" }, available: true);
        options.DefaultVersion = new Version(7, 0);
        options.AbortOnConnectFail = false;
        options.BacklogPolicy = BacklogPolicy.FailFast;
        options.ConnectRetry = 0;
        options.ConnectTimeout = 3000;
        options.IncludeDetailInExceptions = false;
        return await ConnectionMultiplexer.ConnectAsync(options);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var connection in new[] { publisher, cleanup })
            if (connection.IsValueCreated && await connection.Value is { } redis)
                await redis.DisposeAsync();
    }
}
