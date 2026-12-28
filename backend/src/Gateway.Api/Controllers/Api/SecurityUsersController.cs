using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Mappings;
using Gateway.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

[ApiController, Authorize(Roles = "administrator,moderator")]
[Route("api/v1/security/users/{id:guid}")]
public sealed class SecurityUsersController(AccountService accounts, CurrentUser actor) : ControllerBase
{
    [HttpPost("block")]
    public async Task<IActionResult> Block(Guid id, BlockInput input, CancellationToken ct) =>
        (await accounts.ChangeAsync(actor, id, AccountAction.Block, null, ct)).ToActionResult(HttpContext,
            x => Ok(new { user_id = id, status = x.Profile.Status, blocked_at = x.Profile.BlockedAt }));

    [HttpPost("unblock")]
    public async Task<IActionResult> Unblock(Guid id, CancellationToken ct) =>
        (await accounts.ChangeAsync(actor, id, AccountAction.Unblock, null, ct)).ToActionResult(HttpContext,
            x => Ok(new { user_id = id, status = x.Profile.Status }));
}
