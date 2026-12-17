using System.Text.Json.Serialization;

namespace Gateway.Api.Contracts;

public sealed record ApiError(
    string Code,
    string Message,
    [property: JsonPropertyName("trace_id")] string TraceId,
    [property: JsonPropertyName("request_id"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Guid? RequestId = null);
