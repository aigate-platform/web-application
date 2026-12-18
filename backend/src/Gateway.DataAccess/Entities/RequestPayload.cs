namespace Gateway.DataAccess.Entities;

public sealed class RequestPayload
{
    public Guid RequestId { get; set; }
    public required string CheckId { get; set; }
    public required byte[] Ciphertext { get; set; }
    public required string KeyVersion { get; set; }
    public DateTime ExpiresAt { get; set; }
}
