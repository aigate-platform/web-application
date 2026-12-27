using System.Text.Json;
using System.Text.Json.Serialization;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Entities;

namespace Gateway.Api.Contracts;

public sealed record FileLimits(long MaxUserBytes, long MaxFileBytes, int MaxAttachments)
{
    internal static FileLimits From(GatewaySettings s) => new(s.LibraryLimitBytes, s.MaxFileBytes, s.MaxAttachments);
}

public sealed record ClientSettings(FileLimits FileLimits, string[] SupportedExtensions);
public sealed record Retention(long ChatRetentionSeconds, long IncidentRetentionSeconds, long AuditRetentionSeconds,
    long SentContextRetentionSeconds);

public sealed record AdminSettings(FileLimits FileLimits, JsonElement Compression, string SystemPrompt,
    Retention Retention, int[] QuotaWarningPercentages, string CavemanMode)
{
    internal static AdminSettings From(GatewaySettings s) => new(FileLimits.From(s),
        JsonSerializer.Deserialize<JsonElement>(s.Compression), s.SystemPrompt,
        new(s.ChatRetentionSeconds, s.IncidentRetentionSeconds, s.AuditRetentionSeconds, s.ContextRetentionSeconds),
        s.QuotaWarningPercentages, s.CavemanMode);
}

public sealed record InternalSettings(FileLimits FileLimits, JsonElement Compression, long ChatRetentionSeconds,
    string CavemanMode, long SettingsVersion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ContextModel[]? Models);

public sealed record ModelAdmin(Guid ModelId, string Provider, string DeploymentType, string ProviderModelId,
    string TokenizerProfile, string DisplayName, string BaseUrl, bool HasApiKey, bool Enabled, bool Available,
    int ContextWindow, int MaxInputTokens, int MaxOutputTokens, JsonElement GenerationParameters, decimal PriceRubPerToken)
{
    internal static ModelAdmin From(Model m) => new(m.Id, m.Provider, m.DeploymentType, m.ProviderModelId,
        m.TokenizerProfile, m.DisplayName, m.BaseUrl, m.ApiKeyCiphertext != null, m.Enabled, m.Available,
        m.ContextWindow, m.MaxInputTokens, m.MaxOutputTokens, JsonSerializer.Deserialize<JsonElement>(m.GenerationParameters),
        m.PriceRubPerToken);
}

// Never reuse this response for the catalog. Avoid a generated record ToString containing credentials.
public sealed class ModelConnection
{
    internal ModelConnection(Model m, string? key)
    {
        ModelId = m.Id;
        Provider = m.Provider;
        DeploymentType = m.DeploymentType;
        BaseUrl = m.BaseUrl;
        ProviderModelId = m.ProviderModelId;
        ModelConfigVersion = m.ConfigVersion;
        ApiKey = key;
    }

    public Guid ModelId { get; }
    public string Provider { get; }
    public string DeploymentType { get; }
    public string BaseUrl { get; }
    public string ProviderModelId { get; }
    public long ModelConfigVersion { get; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ApiKey { get; }
}

public sealed record AvailabilityObservation(bool Available, DateTime ObservedAt, long ModelConfigVersion)
{
    internal static AvailabilityObservation Parse(JsonElement body)
    {
        Services.Settings.CatalogPolicy.Fields(body, false, "available", "observed_at", "model_config_version", "reason_code");
        if (!body.TryGetProperty("available", out var state) || state.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            !body.TryGetProperty("model_config_version", out var version) || version.ValueKind != JsonValueKind.Number ||
            !version.TryGetInt64(out var number) || number < 1 ||
            !body.TryGetProperty("observed_at", out var time) || time.ValueKind != JsonValueKind.String ||
            !time.TryGetDateTime(out var timestamp) || timestamp.Kind == DateTimeKind.Unspecified ||
            body.TryGetProperty("reason_code", out var code) &&
            (code.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(code.GetString())))
            throw new BadHttpRequestException("Invalid availability observation.");
        return new(state.GetBoolean(), timestamp.ToUniversalTime(), number);
    }
}
