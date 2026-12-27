using System.Text.Json;
using Gateway.DataAccess.Contexts;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;

namespace Gateway.Api.Workers;

// Uses the cleanup ACL, never the publishing credential. Q1 has a hard cap of 64 entries.
internal sealed class GenerationCleanup(IConfiguration configuration, IDbContextFactory<GatewayDbContext> factory,
    ILogger<GenerationCleanup> logger) : BackgroundService
{
    internal const string Stream = "jobs:generation";
    internal const string Group = "routing-workers";
    private static readonly string Script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Redis", "ack_delete.lua"));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var address = configuration["Redis:CleanupConnectionString"];
        if (string.IsNullOrWhiteSpace(address)) return;
        var options = ConfigurationOptions.Parse(address);
        options.AbortOnConnectFail = false;
        options.BacklogPolicy = BacklogPolicy.FailFast;
        using var redis = await ConnectionMultiplexer.ConnectAsync(options);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var db = await factory.CreateDbContextAsync(stoppingToken);
                await SweepAsync(redis.GetDatabase(0), db, stoppingToken, logger);
                await SweepIndexAsync(redis.GetDatabase(0), db, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError("Q1 cleanup failed: {Type}", ex.GetType().Name);
            }
        }
    }

    internal static async Task SweepIndexAsync(IDatabase redis, GatewayDbContext db, CancellationToken ct)
    {
        const string stream = "jobs:indexing", group = "ml-workers";
        // Admission caps the whole stream at 512, so a snapshot also covers the tail.
        var entries = await redis.StreamRangeAsync(stream, count: 512);
        if (entries.Length == 0 && (await redis.StreamPendingAsync(stream, group)).PendingMessageCount == 0) return;
        var active = await db.Messages.Where(m => m.IndexStatus == "queued" || m.IndexStatus == "processing")
            .Select(m => new { m.Id, m.IndexJobId, m.Version }).ToHashSetAsync(ct);
        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (entry.Values.Length == 1 && entry.Values[0].Name == "payload")
                {
                    using var json = JsonDocument.Parse(entry.Values[0].Value.ToString());
                    var root = json.RootElement;
                    if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("source_kind", out var kind)
                        && kind.ValueKind == JsonValueKind.String)
                    {
                        if (kind.GetString() == "file") continue;
                        if (kind.GetString() == "message" && root.TryGetProperty("source_id", out var source)
                            && source.ValueKind == JsonValueKind.String && source.TryGetGuid(out var id)
                            && root.TryGetProperty("job_id", out var job) && job.ValueKind == JsonValueKind.String
                            && job.TryGetGuid(out var jobId) && root.TryGetProperty("version", out var version)
                            && version.ValueKind == JsonValueKind.String &&
                            active.Contains(new { Id = id, IndexJobId = (Guid?)jobId, Version = version.GetString()! })) continue;
                    }
                }
            }
            catch (JsonException) { }
            await redis.ScriptEvaluateAsync(Script, [stream], [entry.Id]);
        }
        foreach (var item in await redis.StreamPendingMessagesAsync(stream, group, 512, RedisValue.Null))
        {
            ct.ThrowIfCancellationRequested();
            if ((await redis.StreamRangeAsync(stream, item.MessageId, item.MessageId, 1)).Length == 0)
                await redis.StreamAcknowledgeAsync(stream, group, item.MessageId);
        }
    }

    internal static Task AcknowledgeAsync(IDatabase redis, RedisValue entryId) =>
        redis.ScriptEvaluateAsync(Script, [Stream], [entryId]);

    internal static (Guid RequestId, DateTime Deadline)? Parse(StreamEntry entry)
    {
        if (entry.Values.Length != 1 || entry.Values[0].Name != "payload") return null;
        try
        {
            using var json = JsonDocument.Parse(entry.Values[0].Value.ToString());
            var root = json.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.EnumerateObject().Count() == 2 &&
                root.TryGetProperty("request_id", out var id) && id.ValueKind == JsonValueKind.String &&
                id.TryGetGuid(out var request) && root.TryGetProperty("deadline_at", out var deadline) &&
                deadline.ValueKind == JsonValueKind.String && deadline.TryGetDateTimeOffset(out var at)) return (request, at.UtcDateTime);
        }
        catch (JsonException) { }
        return null;
    }

    internal static async Task SweepAsync(IDatabase redis, GatewayDbContext db, CancellationToken ct,
        ILogger<GenerationCleanup>? log = null)
    {
        var entries = await redis.StreamRangeAsync(Stream, count: 100);
        var jobs = entries.Select(entry => (entry.Id, Request: Parse(entry)?.RequestId)).ToArray();
        var ids = jobs.Where(j => j.Request.HasValue).Select(j => j.Request!.Value).ToArray();
        var active = await db.Requests.Where(r => ids.Contains(r.Id) && (r.Status == "queued" || r.Status == "processing"))
            .Select(r => r.Id).ToHashSetAsync(ct);
        foreach (var job in jobs)
        {
            ct.ThrowIfCancellationRequested();
            if (job.Request.HasValue && active.Contains(job.Request.Value)) continue;
            try { await AcknowledgeAsync(redis, job.Id); }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                log?.LogError("Q1 entry cleanup failed: {Type}", ex.GetType().Name);
            }
        }
        var pending = await redis.StreamPendingMessagesAsync(Stream, Group, 100, RedisValue.Null);
        foreach (var item in pending)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if ((await redis.StreamRangeAsync(Stream, item.MessageId, item.MessageId, 1)).Length == 0)
                    await redis.StreamAcknowledgeAsync(Stream, Group, item.MessageId);
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                log?.LogError("Q1 pending cleanup failed: {Type}", ex.GetType().Name);
            }
        }
    }
}
