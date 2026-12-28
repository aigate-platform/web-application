using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Gateway.Api.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class InviteInput
{
    [Required, AllowedValues("editor", "viewer")]
    public required string Role { get; init; }

    [JsonNumberHandling(JsonNumberHandling.Strict), AllowedValues(3600, 86400, 604800)]
    public required int TtlSeconds { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AcceptInvitationInput
{
    [Required] public required string Token { get; init; }
}

public sealed record InvitationView(Guid InviteId, Guid ProjectId, string Role, DateTime ExpiresAt, DateTime? RevokedAt);
public sealed record InvitationCreated(InvitationView Invitation, string InviteUrl);
public sealed record MembershipResult(ProjectCard Project, bool AlreadyMember);
