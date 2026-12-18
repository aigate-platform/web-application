namespace Gateway.DataAccess.Entities;

public sealed class FileAccessRevocation
{
    public Guid Id { get; set; }
    public Guid FileId { get; set; }
    public Guid? ChatId { get; set; }
    public DateTime RevokedAt { get; set; }
}
