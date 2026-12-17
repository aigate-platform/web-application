namespace Gateway.DataAccess.Entities;

public sealed class RequestSource
{
    public Guid RequestId { get; set; }
    public int Ordinal { get; set; }
    public required string SourceKind { get; set; }
    public Guid SourceId { get; set; }
    public required string Version { get; set; }
    public Guid? ChatId { get; set; }
    public Guid? ProjectId { get; set; }
    public string? Locator { get; set; }
}
