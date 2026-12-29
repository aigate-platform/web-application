using System.Text.Json.Serialization;

namespace Gateway.Api.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModelChoice(string Mode, Guid? ModelId = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MessageSend(string Text, ModelChoice Model, Guid[] FileIds, Guid[] SkillIds);

public sealed record AcceptedMessage(Guid RequestId, Guid MessageId, Guid ChatId, string Status, DateTime AcceptedAt);
public sealed record PublicNotice(string Code, string Message);
public sealed record GenerationUsage(long? InputTokens, long? OutputTokens, string Kind);
public sealed record PublicSource(string Kind, Guid SourceId, string Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ChatId,
    string Label, string Href,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ProjectId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SourceLocator? Locator = null);

public sealed record SourceLocator(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Page,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Sheet,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Section,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? StartChar,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? EndChar);
public sealed record AnswerMessage(Guid MessageId, Guid ChatId, Guid RequestId, string Text, Guid ModelId,
    DateTime CreatedAt, PublicNotice[] Warnings)
{
    public string Role => "assistant";
    public object? Author => null;
    public Guid[] FileIds => [];
    public PublicSource[] Sources { get; init; } = [];
}

public sealed record RequestState(Guid RequestId, Guid ChatId, Guid MessageId, string Status, DateTime AcceptedAt,
    DateTime UpdatedAt, Guid? ModelId, PublicNotice[] Warnings,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AnswerMessage? Answer,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GenerationUsage? Usage,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PublicNotice? Error);
