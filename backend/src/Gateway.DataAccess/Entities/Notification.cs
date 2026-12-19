namespace Gateway.DataAccess.Entities;

public sealed class Notification
{
    public Guid Id { get; set; }
    public Guid? IncidentId { get; set; }
    public required string Kind { get; set; }
    public Guid? QuotaBucketId { get; set; }
    public int? ThresholdPercent { get; set; }
    public Guid RecipientId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
}
