namespace Gateway.DataAccess.Entities;

public sealed class RequestFile
{
    public Guid RequestId { get; set; }
    public Guid FileId { get; set; }
    public int Ordinal { get; set; }
}
