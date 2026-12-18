namespace Gateway.DataAccess.Entities;

public sealed class GatewaySettings
{
    public bool Singleton { get; set; } = true;
    public required string SystemPrompt { get; set; }
    public long LibraryLimitBytes { get; set; }
    public long MaxFileBytes { get; set; }
    public int MaxAttachments { get; set; }
    public required string Compression { get; set; }
    public string CavemanMode { get; set; } = "lite";
    public long ChatRetentionSeconds { get; set; }
    public long IncidentRetentionSeconds { get; set; }
    public long AuditRetentionSeconds { get; set; }
    public long ContextRetentionSeconds { get; set; }
    public required int[] QuotaWarningPercentages { get; set; }
    public required string QuotaTimezone { get; set; }
    public long ConfigVersion { get; set; } = 1;
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
}
