using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Contracts;

public sealed class UsageQuery
{
    [Required] public string From { get; init; } = "";
    [Required] public string To { get; init; } = "";
    [Required, FromQuery(Name = "group_by")] public string GroupBy { get; init; } = "";
    [FromQuery(Name = "model_id")] public Guid? ModelId { get; init; }
    [Range(1, 100)] public int Limit { get; init; } = 20;
    public string? Cursor { get; init; }
}

public sealed record UsageBucket(
    Guid? ModelId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? UserId,
    DateTime StartsAt, DateTime EndsAt,
    decimal ActualInputTokens, decimal ActualOutputTokens,
    decimal EstimatedInputTokens, decimal EstimatedOutputTokens,
    long UnknownUsageRequests, long CompletedRequests, long FailedRequests, long AcceptedRequests);

public sealed record UsageReport(DateTime From, DateTime To, string GroupBy, UsageBucket[] Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor);
