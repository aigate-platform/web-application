namespace Gateway.DataAccess.Entities;

public sealed class DlpCheck
{
    public Guid RequestId { get; set; }
    public required string CheckId { get; set; }
    public Guid ModelId { get; set; }
    public required string Status { get; set; }
    public string? PayloadSha256 { get; set; }
    public long ReplacementCount { get; set; }
    public string[] TriggeredRuleIds { get; set; } = [];
    public string EntityCounts { get; set; } = "{}";
    public string? ErrorCode { get; set; }
    public required byte[] EventFingerprint { get; set; }
    public DateTime CreatedAt { get; set; }
}
