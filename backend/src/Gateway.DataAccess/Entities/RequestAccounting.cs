namespace Gateway.DataAccess.Entities;

public sealed class RequestAccounting
{
    public Guid RequestId { get; set; }
    public Guid ActorId { get; set; }
    public required byte[] IdempotencyDigest { get; set; }
    public required byte[] PayloadFingerprint { get; set; }
    public DateTime AcceptedAt { get; set; }
    public required string Status { get; set; }
    public Guid? ModelId { get; set; }
    public DateTime? FinishedAt { get; set; }
    public bool Attempted { get; set; }
    public string UsageKind { get; set; } = "unknown";
    public long? InputTokens { get; set; }
    public long? OutputTokens { get; set; }
    public long ChargedTokens { get; set; }
}
