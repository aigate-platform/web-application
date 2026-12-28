using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Gateway.Api.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ProjectTitleInput
{
    [Required, StringLength(256)] public required string Title { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class MemberRoleInput
{
    [Required, AllowedValues("editor", "viewer")] public required string Role { get; init; }
}

public sealed record ProjectCard(Guid ProjectId, string Title, string MyRole, Guid OwnerId, DateTime CreatedAt);
public sealed record MemberCard(Guid UserId, string DisplayName, string Role);
