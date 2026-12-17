namespace Gateway.DataAccess.Entities;

public sealed class Model
{
    public Guid Id { get; set; }
    public required string Provider { get; set; }
    public required string DeploymentType { get; set; }
    public required string TokenizerProfile { get; set; }
    public required string ProviderModelId { get; set; }
    public required string DisplayName { get; set; }
    public required string BaseUrl { get; set; }
    public byte[]? ApiKeyCiphertext { get; set; }
    public string? ApiKeyKeyVersion { get; set; }
    public bool Enabled { get; set; } = true;
    public bool Available { get; set; }
    public DateTime? AvailabilityCheckedAt { get; set; }
    public int ContextWindow { get; set; }
    public int MaxInputTokens { get; set; }
    public int MaxOutputTokens { get; set; }
    public decimal PriceRubPerToken { get; set; }
    public string GenerationParameters { get; set; } = "{}";
    public long ConfigVersion { get; set; } = 1;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
