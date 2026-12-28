using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Gateway.Api.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class LoginInput
{
    [Required, StringLength(256)] public required string Login { get; init; }
    [Required] public required string Password { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class PasswordChangeInput
{
    [Required] public required string CurrentPassword { get; init; }
    [Required] public required string NewPassword { get; init; }
}

public sealed record AccountProfile(Guid UserId, string Login, string DisplayName, string Role,
    bool IsPrimaryAdmin, string Status, bool MustChangePassword, DateTime CreatedAt, DateTime? BlockedAt);
public sealed record SessionResponse(AccountProfile Account, string CsrfToken, DateTime ExpiresAt);
