namespace Gateway.DataAccess.Entities;

public sealed class Message
{
    public Guid Id { get; set; }
    public Guid RequestId { get; set; }
    public Guid ChatId { get; set; }
    public required string Role { get; set; }
    public required string Text { get; set; }
    public Guid? AuthorId { get; set; }
    public string? AuthorLabel { get; set; }
    public Guid? ModelId { get; set; }
    public string Version { get; set; } = "v1";
    public DateTime CreatedAt { get; set; }
    public Guid? IndexJobId { get; set; }
    public string IndexStatus { get; set; } = "not_started";
    public DateTime? IndexDeadlineAt { get; set; }
    public string? IndexErrorCode { get; set; }
}
