using System.Security.Claims;

namespace Gateway.Api.Auth;

public sealed record CurrentUser(Guid UserId, Guid SessionId, string Role, bool IsPrimaryAdmin,
    bool MustChangePassword)
{
    internal static CurrentUser FromPrincipal(ClaimsPrincipal principal)
    {
        var identity = principal.Identities.Single(i => i.IsAuthenticated &&
            i.AuthenticationType == SessionAuthenticationHandler.SchemeName);
        string ClaimValue(string name) => identity.FindFirst(name)?.Value
            ?? throw new InvalidOperationException("Missing session claim.");

        return new CurrentUser(Guid.Parse(ClaimValue(ClaimTypes.NameIdentifier)),
            Guid.Parse(ClaimValue(ClaimTypes.Sid)), ClaimValue(ClaimTypes.Role),
            bool.Parse(ClaimValue("is_primary_admin")), bool.Parse(ClaimValue("must_change_password")));
    }
}
