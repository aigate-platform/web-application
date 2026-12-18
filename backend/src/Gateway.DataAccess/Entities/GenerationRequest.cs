namespace Gateway.DataAccess.Entities;

public sealed class GenerationRequest
{
    public Guid Id { get; set; }
    public Guid ChatId { get; set; }
    public required string Status { get; set; }
    public string? Stage { get; set; }
    public DateTime DeadlineAt { get; set; }
    public Guid? ExecutionId { get; set; }
    public string? WorkerId { get; set; }
    public required string SelectionMode { get; set; }
    public Guid? SelectedModelId { get; set; }
    public Guid[] SelectedSkillIds { get; set; } = [];
    public Guid? DispatchId { get; set; }
    public DateTime? DispatchAt { get; set; }
    public string? DispatchCheckId { get; set; }
    public string? Delivery { get; set; }
    public string? ProcessingConfig { get; set; }
    public string Warnings { get; set; } = "[]";
    public string? ErrorCode { get; set; }
    public byte[]? FinalizeFingerprint { get; set; }
    public DateTime UpdatedAt { get; set; }
}
