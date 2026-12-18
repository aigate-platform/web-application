namespace Gateway.DataAccess.Entities;

public sealed class ProjectMember
{
    public Guid ProjectId { get; set; }
    public Guid UserId { get; set; }
    public required string Role { get; set; }
    public DateTime JoinedAt { get; set; }
}
