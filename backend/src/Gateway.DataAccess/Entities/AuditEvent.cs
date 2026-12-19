namespace Gateway.DataAccess.Entities;

public sealed class AuditEvent
{
    public Guid Id { get; set; }
    public Guid? ActorId { get; set; }
    public required string ActorLabel { get; set; }
    public required string Action { get; set; }
    public required string TargetKind { get; set; }
    public required string TargetId { get; set; }
    public string SafeDetails { get; set; } = "{}";
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}
