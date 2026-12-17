namespace Gateway.DataAccess.Entities;

public sealed class Incident
{
    public Guid Id { get; set; }
    public Guid RequestId { get; set; }
    public required string Kind { get; set; }
    public required string EventKey { get; set; }
    public Guid ActorId { get; set; }
    public Guid? ModelId { get; set; }
    public long ReplacementCount { get; set; }
    public string[] RuleIds { get; set; } = [];
    public string? ErrorCode { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}
