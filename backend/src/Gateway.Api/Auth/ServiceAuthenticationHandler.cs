using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Gateway.Api.Mappings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Gateway.Api.Auth;

internal sealed record ServiceCredential(string Caller, string Audience, string Sha256, string[] Operations);

internal sealed class ServiceCredentials
{
    private readonly ServiceCredential[] credentials;

    public ServiceCredentials(IConfiguration configuration)
    {
        var file = configuration["INBOUND_SERVICE_CREDENTIALS_FILE"];
        credentials = string.IsNullOrWhiteSpace(file) ? [] :
            JsonSerializer.Deserialize<ServiceCredential[]>(File.ReadAllBytes(file), JsonSerializerOptions.Web)
                ?? throw new InvalidOperationException("Missing service credentials.");
        if (credentials.Any(c => c.Caller is not ("Routing" or "File" or "ML") ||
            c.Audience != "Backend" || c.Operations is not { Length: > 0 } ||
            c.Sha256 is not { Length: 64 } || !c.Sha256.All(char.IsAsciiHexDigit)) ||
            credentials.Select(c => c.Sha256).Distinct(StringComparer.OrdinalIgnoreCase).Count() != credentials.Length)
            throw new InvalidOperationException("Invalid service credentials.");
    }

    public ServiceCredential? Match(string token)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return credentials.SingleOrDefault(c =>
            CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(c.Sha256)));
    }
}

[AttributeUsage(AttributeTargets.Method)]
internal sealed class ServiceOperationAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

internal sealed class ServiceAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    ServiceCredentials credentials) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    internal const string SchemeName = "ServiceBearer";
    private bool forbidden;

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var operation = Context.GetEndpoint()?.Metadata.GetMetadata<ServiceOperationAttribute>()?.Name;
        var header = Request.Headers.Authorization;
        if (operation is null || !Request.Path.StartsWithSegments("/internal/v1") || !Request.IsHttps ||
            header.Count != 1 || header[0] is not { Length: > 7 } value ||
            !value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ||
            credentials.Match(value[7..]) is not { } service)
            return Task.FromResult(AuthenticateResult.NoResult());
        var allowed = operation switch
        {
            "access/check" => true,
            "settings" => service.Caller is "Routing" or "File",
            "sources/messages/read" or "sources/messages/index-status" => service.Caller == "ML",
            _ => service.Caller == "Routing"
        };
        if (!service.Operations.Contains(operation) || !allowed)
        {
            forbidden = true;
            return Task.FromResult(AuthenticateResult.Fail("Service operation denied."));
        }
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, service.Caller)], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new(new ClaimsPrincipal(identity), SchemeName)));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        ApiErrors.FromStatus(forbidden ? 403 : 401).WriteAsync(Context);
}
