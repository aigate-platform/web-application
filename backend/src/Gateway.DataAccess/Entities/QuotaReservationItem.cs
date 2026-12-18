namespace Gateway.DataAccess.Entities;

public sealed class QuotaReservationItem
{
    public Guid ReservationId { get; set; }
    public Guid BucketId { get; set; }
    public long ReservedTokens { get; set; }
}
