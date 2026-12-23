using System.Text.Json.Serialization;

namespace Gateway.Api.Contracts;

public sealed record JournalPage<T>(T[] Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? NextCursor);

public sealed record IncidentSummary(Guid IncidentId, Guid RequestId, Guid ChatId, Guid UserId,
    string? UserDisplayName, Guid? ModelId, string? ModelDisplayName, DateTime CreatedAt,
    string Kind, long ReplacementCount, string[] RuleIds, string? ErrorCode, string Delivery);

public sealed record IncidentUser(Guid UserId, string? DisplayName);
public sealed record IncidentModel(Guid ModelId, string? DisplayName);
public sealed record IncidentRule(string RuleId);
public sealed record IncidentFilterOptions(IncidentUser[] Users, IncidentModel[] Models, IncidentRule[] Rules);

public sealed record IncidentDetail(IncidentSummary Incident, OriginalMessage? OriginalMessage,
    bool ChatAvailable, bool ContextAvailable);
public sealed record MessageAuthor(Guid UserId, string DisplayName, bool Deleted);
public sealed record OriginalMessage(Guid MessageId, Guid ChatId, Guid RequestId, string Text, MessageAuthor Author,
    DateTime CreatedAt, Guid[] FileIds)
{
    public string Role => "user";
    public Guid? ModelId => null;
    public PublicSource[] Sources => [];
    public PublicNotice[] Warnings => [];
}

public sealed record ServiceChat(Guid ChatId, string Title, Guid? ProjectId, string? ProjectName,
    DateTime? DeletedAt, Guid? DeletedBy, DateTime? PurgeAfter, Guid OwnerId);
public sealed record ChatProject(Guid ProjectId, string? ProjectName);
public sealed record AdminChatFilterOptions(ChatProject[] Projects);
