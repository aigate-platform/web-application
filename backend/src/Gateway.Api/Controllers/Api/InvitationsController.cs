using System.ComponentModel.DataAnnotations;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Mappings;
using Gateway.Api.Services.Projects;
using Gateway.Api.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Gateway.Api.Controllers.Api;

[ApiController, Authorize]
[Route("api/v1")]
public sealed class InvitationsController(InvitationService invitations, CurrentUser actor,
    IOptions<SessionSettings> session) : ControllerBase
{
    [HttpGet("projects/{id:guid}/invitations")]
    [ProducesResponseType<JournalPage<InvitationView>>(200)]
    public async Task<IActionResult> ListInvites(Guid id, Guid? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20)
    {
        if (Request.Query.Any(p => p.Value.Count != 1 || string.IsNullOrWhiteSpace(p.Value[0])))
            throw new BadHttpRequestException("Invalid pagination.");
        var page = await invitations.ListAsync(actor, id, cursor, limit, ct);
        return page == null ? ApiErrors.FromStatus(404).Result(HttpContext) : Ok(page);
    }

    [HttpPost("projects/{id:guid}/invitations")]
    [ProducesResponseType<InvitationCreated>(201)]
    public async Task<IActionResult> CreateInvite(Guid id, InviteInput input, CancellationToken ct)
    {
        var link = await invitations.IssueAsync(actor, id, input.Role, input.TtlSeconds, ct);
        if (link == null) return ApiErrors.FromStatus(403).Result(HttpContext);
        // The UI reads the fragment after login. Never use the caller's Host or put the token in a query.
        var url = $"{session.Value.PublicOrigin}/invite#{link.Token}";
        return StatusCode(201, new InvitationCreated(new(link.Id, id, input.Role, link.ExpiresAt, null), url));
    }

    [HttpDelete("projects/{id:guid}/invitations/{invite_id:guid}")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> RevokeInvite(Guid id, [FromRoute(Name = "invite_id")] Guid inviteId,
        CancellationToken ct) =>
        (await invitations.RevokeAsync(actor, id, inviteId, ct))
            .ToActionResult(HttpContext, _ => NoContent());

    [HttpPost("invitations/accept")]
    [ProducesResponseType<MembershipResult>(200)]
    public async Task<IActionResult> AcceptInvite(AcceptInvitationInput input, CancellationToken ct) =>
        (await invitations.AcceptAsync(actor, input.Token, ct)).ToActionResult(HttpContext, Ok);
}
