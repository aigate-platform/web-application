using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using Gateway.Api.Mappings;
using Gateway.Api.Services;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Gateway.Api.Auth;

internal sealed class SessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    SessionTokens tokens, SessionReader sessions, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "GatewaySession";
    private bool expired;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var endpoint = Context.GetEndpoint();
        if (endpoint is null || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null ||
            !Request.Path.StartsWithSegments("/api/v1") || !Request.IsHttps ||
            !Request.Cookies.TryGetValue(SessionTokens.CookieName, out var token) || token.Length != 43)
            return AuthenticateResult.NoResult();

        var session = await sessions.FindAsync(tokens.Digest(token), Context.RequestAborted);
        if (session is null || !CryptographicOperations.FixedTimeEquals(session.CsrfDigest, tokens.CsrfDigest(token)))
            return AuthenticateResult.Fail("Invalid session.");

        var now = clock.GetUtcNow().UtcDateTime;
        if (now < session.CreatedAt || now >= session.ExpiresAt || now - session.CreatedAt >= SessionTokens.Lifetime)
        {
            expired = true;
            return AuthenticateResult.Fail("Expired session.");
        }

        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, session.UserId.ToString()),
            new Claim(ClaimTypes.Sid, session.SessionId.ToString()),
            new Claim(ClaimTypes.Role, session.Role),
            new Claim("is_primary_admin", session.IsPrimaryAdmin.ToString()),
            new Claim("must_change_password", session.MustChangePassword.ToString())
        ], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        expired ? ApiErrors.FromService(ServiceError.SessionExpired).WriteAsync(Context)
                : base.HandleChallengeAsync(properties);
}
