using System.Diagnostics;
using System.Net;
using Gateway.Api.Health;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Gateway.Api.Extensions;

internal static class MonitoringExtensions
{
    // Run before forwarded headers, authentication, Swagger and endpoint routing. Host headers
    // and client-supplied forwarding headers must not select the listener or the allowed peer.
    internal static void UseGatewayMonitoring(this WebApplication app)
    {
        var metrics = app.Services.GetRequiredService<GatewayMetrics>();
        var checks = app.Services.GetRequiredService<HealthCheckService>();
        var allowed = app.Configuration["Metrics:AllowedPeer"];
        var peer = string.IsNullOrWhiteSpace(allowed) ? null : IPAddress.Parse(allowed).MapToIPv6();
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (context.Connection.LocalPort == 9101)
            {
                var ip = context.Connection.RemoteIpAddress;
                if (ip == null || !(peer == null ? IPAddress.IsLoopback(ip) : peer.Equals(ip.MapToIPv6())) ||
                    !HttpMethods.IsGet(request.Method) || request.Path != "/metrics")
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                await metrics.ExportAsync(context, checks);
                return;
            }
            if (request.Path.StartsWithSegments("/metrics"))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            var external = request.Path.StartsWithSegments("/api/v1");
            if (!external && !request.Path.StartsWithSegments("/internal/v1"))
            {
                await next(context);
                return;
            }
            var start = Stopwatch.GetTimestamp();
            try { await next(context); }
            finally
            {
                metrics.ObserveRequest(external, context.Response.StatusCode, Stopwatch.GetElapsedTime(start).TotalSeconds);
            }
        });
    }
}
