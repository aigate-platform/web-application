using Gateway.Api.Mappings;

namespace Gateway.Api.Middleware;

internal sealed class PublicApiMiddleware(RequestDelegate next, ILogger<PublicApiMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var response = context.Response;
        response.OnStarting(() =>
        {
            response.Headers["X-Trace-Id"] = context.TraceIdentifier;
            response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });

        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            // Exception messages can contain request data or provider credentials.
            logger.LogError("Public API failure {ErrorType} TraceId={TraceId}",
                exception.GetType().Name, context.TraceIdentifier);
            if (response.HasStarted)
            {
                context.Abort();
                return;
            }

            response.Clear();
            var status = exception is BadHttpRequestException badRequest ? badRequest.StatusCode : 500;
            await ApiErrors.FromStatus(status).WriteAsync(context);
        }

        // Log the route template only. Raw URLs can contain invitation tokens.
        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        logger.LogInformation("Public API {Route} returned {StatusCode} TraceId={TraceId}",
            route ?? "unmatched", response.StatusCode, context.TraceIdentifier);
    }
}
