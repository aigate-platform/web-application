namespace Gateway.DataAccess.Entities;

public sealed class User
{
    public Guid Id { get; set; }
    public string? Login { get; set; }
    public required string DisplayName { get; set; }
    public string? PasswordHash { get; set; }
    public required string Role { get; set; }
    public bool IsPrimaryAdmin { get; set; }
    public bool MustChangePassword { get; set; } = true;
    public DateTime? BlockedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
