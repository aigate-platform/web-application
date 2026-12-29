using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Gateway.Api.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateAccountInput
{
    [Required, StringLength(256)] public required string Login { get; init; }
    [Required, StringLength(256)] public required string DisplayName { get; init; }
    [Required, RegularExpression("administrator|moderator|user")] public required string Role { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class PatchAccountInput : IValidatableObject
{
    private string? login, displayName, role;
    public string? Login { get => login; init => login = value ?? throw new System.Text.Json.JsonException(); }
    public string? DisplayName { get => displayName; init => displayName = value ?? throw new System.Text.Json.JsonException(); }
    public string? Role { get => role; init => role = value ?? throw new System.Text.Json.JsonException(); }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Login == null && DisplayName == null && Role == null ||
            Login != null && (Login.Length > 256 || string.IsNullOrWhiteSpace(Login)) ||
            DisplayName != null && (DisplayName.Length > 256 || string.IsNullOrWhiteSpace(DisplayName)) ||
            Role is not (null or "administrator" or "moderator" or "user"))
            yield return new ValidationResult("Invalid account patch.");
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class BlockInput { }

public sealed record CreatedAccount(AccountProfile Account, string InitialPassword);
public sealed record ResetPasswordResult(string InitialPassword);
