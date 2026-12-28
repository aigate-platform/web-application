using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Gateway.Api.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateChatInput
{
    private Guid? projectId;
    [Required, StringLength(256)] public required string Title { get; init; }
    public Guid? ProjectId { get => projectId; init => projectId = value ?? throw new System.Text.Json.JsonException(); }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RenameChatInput
{
    [Required, StringLength(256)] public required string Title { get; init; }
}

public sealed record ChatCard(Guid ChatId, string Title, Guid? ProjectId, DateTime CreatedAt,
    DateTime UpdatedAt, Guid? ActiveRequestId, bool CanWrite);
public sealed record ChatSearchHit(Guid ChatId, Guid? ProjectId, string Title, Guid? MessageId, string Snippet);
public sealed record ChatMessage(Guid MessageId, Guid ChatId, Guid RequestId, string Role, string Text,
    MessageAuthor? Author, Guid? ModelId, DateTime CreatedAt, Guid[] FileIds, PublicSource[] Sources, PublicNotice[] Warnings);
