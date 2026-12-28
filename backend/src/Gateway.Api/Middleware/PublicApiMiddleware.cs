using Gateway.Api.Services;
using Gateway.Api.Services.Generation;
using Gateway.Api.Auth;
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
            if (context.GetEndpoint()?.Metadata.GetMetadata<ServiceOperationAttribute>() != null)
            {
                var trace = context.Request.Headers["X-Trace-Id"];
                if (trace.Count != 1 || trace[0] is not { Length: > 0 and <= 128 } value ||
                    value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
                    throw new BadHttpRequestException("Invalid trace header.");
                context.TraceIdentifier = value;
            }
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            return;
        }
        catch (GenerationConflictException)
        {
            await ApiErrors.FromStatus(409).WriteAsync(context);
        }
        catch (AccessDeniedException)
        {
            await ApiErrors.FromStatus(403).WriteAsync(context);
        }
        catch (ResourceNotFoundException)
        {
            await ApiErrors.FromStatus(404).WriteAsync(context);
        }
        catch (ConfigurationChangedException)
        {
            await new ApiErrors.ErrorDefinition(409, "CONFIG_CHANGED", "Конфигурация изменилась.").WriteAsync(context);
        }
        catch (ArgumentOutOfRangeException e) when (e.ParamName == nameof(TokenEstimate.InputTokens))
        {
            await ApiErrors.FromStatus(400).WriteAsync(context);
        }
        catch (Exception exception)
        {
            // Exception messages can contain request data or provider credentials.
            logger.LogError("API failure {ErrorType} TraceId={TraceId}",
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
        logger.LogInformation("API {Route} returned {StatusCode} TraceId={TraceId}",
            route ?? "unmatched", response.StatusCode, context.TraceIdentifier);
    }
}
