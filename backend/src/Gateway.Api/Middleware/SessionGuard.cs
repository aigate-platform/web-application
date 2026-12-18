using System.Security.Cryptography;
using System.Text;
using Gateway.Api.Auth;
using Gateway.Api.Mappings;
using Gateway.Api.Services;
using Gateway.Api.Settings;
using Microsoft.Extensions.Options;

namespace Gateway.Api.Middleware;

internal sealed class SessionGuard(RequestDelegate next, IOptions<SessionSettings> settings)
{
    public Task InvokeAsync(HttpContext context, SessionTokens tokens)
    {
        var request = context.Request;
        if (!request.Path.StartsWithSegments("/api/v1", out var path))
            return next(context);

        var route = path.Value?.TrimEnd('/');
        bool Matches(string method, string target) =>
            request.Method == method && string.Equals(route, target, StringComparison.OrdinalIgnoreCase);
        var login = Matches("POST", "/auth/login");
        if (!request.IsHttps)
            return ApiErrors.FromStatus(403).WriteAsync(context);

        if (!login)
        {
            if (context.User.Identity?.IsAuthenticated != true)
                return ApiErrors.FromStatus(401).WriteAsync(context);

            var actor = context.RequestServices.GetRequiredService<CurrentUser>();
            if (actor.MustChangePassword && !Matches("GET", "/auth/me") &&
                !Matches("POST", "/auth/password") && !Matches("POST", "/auth/logout"))
                return ApiErrors.FromService(ServiceError.PasswordChangeRequired).WriteAsync(context);
        }

        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) &&
            !HttpMethods.IsOptions(request.Method))
        {
            var origin = request.Headers.Origin;
            if (origin.Count != 1 || !string.Equals(origin[0], settings.Value.PublicOrigin, StringComparison.OrdinalIgnoreCase))
                return ApiErrors.FromStatus(403).WriteAsync(context);

            if (!login)
            {
                var header = request.Headers["X-CSRF-Token"];
                if (header.Count != 1 || header[0] is not { Length: 43 } csrf ||
                    !request.Cookies.TryGetValue(SessionTokens.CookieName, out var token) ||
                    !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(csrf),
                        Encoding.UTF8.GetBytes(tokens.CsrfToken(token))))
                    return ApiErrors.FromService(ServiceError.CsrfInvalid).WriteAsync(context);
            }
        }

        return next(context);
    }
}
