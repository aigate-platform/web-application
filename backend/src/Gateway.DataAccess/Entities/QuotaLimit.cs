namespace Gateway.DataAccess.Entities;

public sealed class QuotaLimit
{
    public Guid UserId { get; set; }
    public Guid ModelId { get; set; }
    public long HourLimit { get; set; }
    public long DayLimit { get; set; }
    public long WeekLimit { get; set; }
    public DateTime UpdatedAt { get; set; }
}
