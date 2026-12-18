using System.Net;

namespace Gateway.Api.Settings;

public sealed class SessionSettings
{
    public string PublicOrigin { get; init; } = "";
    public string? TrustedProxy { get; init; }

    internal bool IsValid() =>
        Uri.TryCreate(PublicOrigin, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        string.Equals(PublicOrigin, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase) &&
        uri.UserInfo.Length == 0 && (string.IsNullOrEmpty(TrustedProxy) || IPAddress.TryParse(TrustedProxy, out _));
}
