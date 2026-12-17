namespace Gateway.DataAccess.Entities;

public sealed class QuotaReservation
{
    public Guid Id { get; set; }
    public Guid RequestId { get; set; }
    public Guid ModelId { get; set; }
    public long InputEstimate { get; set; }
    public long OutputEstimate { get; set; }
    public required string State { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
}
