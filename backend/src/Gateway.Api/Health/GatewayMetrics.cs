using Microsoft.Extensions.Diagnostics.HealthChecks;
using Prometheus;
using StackExchange.Redis;
using Gateway.Api.Services.Generation;

namespace Gateway.Api.Health;

// A private registry prevents default middleware and third-party collectors from exporting
// process details, route values, trace exemplars or application payloads.
internal sealed class GatewayMetrics
{
    private readonly CollectorRegistry registry = Metrics.NewCustomRegistry();
    private readonly Counter requests, published;
    private readonly Histogram elapsed;
    private readonly Gauge ready, redis, entries, pending, lag, lagKnown;

    public GatewayMetrics()
    {
        var factory = Metrics.WithCustomRegistry(registry);
        ready = factory.CreateGauge("gateway_backend_ready", "All Backend readiness checks succeeded.");
        redis = factory.CreateGauge("gateway_redis_up", "Publisher and cleanup connections and groups are ready.");
        requests = factory.CreateCounter("gateway_http_requests_total", "Backend API responses by status class.",
            new CounterConfiguration { LabelNames = ["api", "status"] });
        elapsed = factory.CreateHistogram("gateway_http_request_duration_seconds", "Backend API handling time.",
            new HistogramConfiguration { LabelNames = ["api"] });
        published = factory.CreateCounter("gateway_queue_publish_total", "Publish outcomes, including uncertain delivery.",
            new CounterConfiguration { LabelNames = ["queue", "result"] });
        Gauge QueueGauge(string name, string help) =>
            factory.CreateGauge(name, help, new GaugeConfiguration { LabelNames = ["queue"] });
        entries = QueueGauge("gateway_queue_entries", "Stream length, including terminal entries.");
        pending = QueueGauge("gateway_queue_pending", "Delivered entries not yet acknowledged.");
        lag = QueueGauge("gateway_queue_lag", "Undelivered entries, NaN if unknown.");
        lagKnown = QueueGauge("gateway_queue_lag_known", "Redis reported a numeric group lag.");
    }

    internal void ObserveQueue(string queue, long count, StreamGroupInfo group)
    {
        entries.WithLabels(queue).Set(count);
        pending.WithLabels(queue).Set(group.PendingMessageCount);
        lagKnown.WithLabels(queue).Set(group.Lag.HasValue ? 1 : 0);
        lag.WithLabels(queue).Set(group.Lag.HasValue ? group.Lag.Value : double.NaN);
    }

    internal void ObserveRequest(bool external, int status, double seconds)
    {
        var api = external ? "public" : "internal";
        var code = status switch { >= 500 => "5xx", >= 400 => "4xx", >= 300 => "3xx", _ => "2xx" };
        requests.WithLabels(api, code).Inc();
        elapsed.WithLabels(api).Observe(seconds);
    }

    internal void ObservePublish(bool generation, PublishOutcome outcome) =>
        published.WithLabels(generation ? "generation" : "indexing", outcome switch
        {
            PublishOutcome.Published => "published",
            PublishOutcome.Rejected => "rejected",
            _ => "unknown"
        }).Inc();

    internal async Task ExportAsync(HttpContext context, HealthCheckService checks)
    {
        var ct = context.RequestAborted;
        var report = await checks.CheckHealthAsync(ct);
        ready.Set(report.Status == HealthStatus.Healthy ? 1 : 0);
        redis.Set(report.Entries.TryGetValue("redis", out var check) && check.Status == HealthStatus.Healthy ? 1 : 0);
        context.Response.Headers.CacheControl = "no-store";
        context.Response.ContentType = "text/plain; version=0.0.4; charset=utf-8";
        await registry.CollectAndExportAsTextAsync(context.Response.Body, ct);
    }
}
