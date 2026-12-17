namespace Gateway.DataAccess.Entities;

public sealed class QuotaBucket
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid ModelId { get; set; }
    public required string Period { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public long UsedTokens { get; set; }
    public long ReservedTokens { get; set; }
    public DateTime? LastResetAt { get; set; }
}
