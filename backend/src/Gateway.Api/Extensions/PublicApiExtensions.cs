using Gateway.Api.Mappings;
using Gateway.Api.Middleware;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Gateway.Api.Extensions;

internal static class PublicApiExtensions
{
    public static void AddGatewayLogging(this IServiceCollection services) =>
        services.AddSerilog((provider, config) => config
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
            .Enrich.With(new RemoveRequestPath())
            .ReadFrom.Services(provider)
            .WriteTo.Console(new CompactJsonFormatter()));

    // ASP.NET adds the full path (including invitation tokens) via its request scope.
    private sealed class RemoveRequestPath : ILogEventEnricher
    {
        public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory) =>
            logEvent.RemovePropertyIfPresent("RequestPath");
    }

    public static void UsePublicApi(this IApplicationBuilder app) =>
        app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/v1") ||
            context.Request.Path.StartsWithSegments("/internal/v1"), branch =>
        {
            branch.UseMiddleware<PublicApiMiddleware>();
            branch.UseStatusCodePages(status =>
            {
                var context = status.HttpContext;
                return ApiErrors.FromStatus(context.Response.StatusCode).WriteAsync(context);
            });
        });
}
