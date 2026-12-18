using System.Security.Cryptography;
using System.Text;
using Gateway.DataAccess.Entities;
using Microsoft.AspNetCore.WebUtilities;

namespace Gateway.Api.Auth;

public sealed class SessionTokens
{
    public const string CookieName = "__Host-gateway_session";
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);
    private readonly byte[] key;
    private readonly TimeProvider clock;

    internal SessionTokens(byte[] key, TimeProvider clock)
    {
        if (key.Length != 32)
            throw new InvalidOperationException("The session HMAC key must contain exactly 32 random bytes.");
        this.key = key;
        this.clock = clock;
    }

    // Persist only the returned entity. Set the cookie after committing the transaction.
    public Session Create(Guid userId, out string token)
    {
        token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var now = clock.GetUtcNow().UtcDateTime;
        return new Session
        {
            UserId = userId,
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
            TokenDigest = Digest(token),
            CsrfDigest = CsrfDigest(token)
        };
    }

    public string CsrfToken(string token) => WebEncoders.Base64UrlEncode(Mac("csrf:", token));
    internal byte[] Digest(string token) => Mac("session:", token);
    internal byte[] CsrfDigest(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(CsrfToken(token)));
    private byte[] Mac(string purpose, string token) =>
        HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(purpose + token));

    private static CookieOptions Cookie() => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = "/"
    };

    public static void SetCookie(HttpResponse response, string token, DateTime expiresAt)
    {
        var options = Cookie();
        options.Expires = new DateTimeOffset(expiresAt, TimeSpan.Zero);
        response.Cookies.Append(CookieName, token, options);
    }

    public static void ClearCookie(HttpResponse response) => response.Cookies.Delete(CookieName, Cookie());
}
