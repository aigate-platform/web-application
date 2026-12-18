namespace Gateway.DataAccess.Entities;

public sealed class Invitation
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid CreatedBy { get; set; }
    public required byte[] TokenDigest { get; set; }
    public required string Role { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}
