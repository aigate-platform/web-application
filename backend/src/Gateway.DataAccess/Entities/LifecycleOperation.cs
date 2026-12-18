namespace Gateway.DataAccess.Entities;

public sealed class LifecycleOperation
{
    public Guid Id { get; set; }
    public required string Action { get; set; }
    public required string TargetKind { get; set; }
    public Guid TargetId { get; set; }
    public string TargetScope { get; set; } = "{}";
    public string FileState { get; set; } = "pending";
    public string MlState { get; set; } = "pending";
    public string State { get; set; } = "pending";
    public string? ErrorCode { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime DeadlineAt { get; set; }
    public DateTime? FinishedAt { get; set; }
}
