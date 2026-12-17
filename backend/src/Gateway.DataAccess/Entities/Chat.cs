namespace Gateway.DataAccess.Entities;

public sealed class Chat
{
    public Guid Id { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? PersonalOwnerId { get; set; }
    public Guid CreatedBy { get; set; }
    public required string Title { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
    public Guid? DeletedBy { get; set; }
    public DateTime? PurgeAfter { get; set; }
}
