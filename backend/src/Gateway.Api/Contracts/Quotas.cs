using System.Text.Json;
using System.Text.Json.Serialization;
using Gateway.Api.Services.Generation;

namespace Gateway.Api.Contracts;

public sealed record QuotaLimits([property: JsonRequired] long Hour, [property: JsonRequired] long Day,
    [property: JsonRequired] long Week);

public sealed record QuotaReset([property: JsonRequired] Guid ModelId, [property: JsonRequired] string[] Periods);

public sealed record ModelQuota(Guid ModelId, QuotaPeriod[] Periods);
public sealed record QuotaList(ModelQuota[] Items);

// Keep strict input names and numbers local to the two administrative writes.
internal sealed class QuotaInputConverter<T> : JsonConverter<T> where T : class
{
    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };

    public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize<T>(ref reader, Strict);

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value, Strict);
}
