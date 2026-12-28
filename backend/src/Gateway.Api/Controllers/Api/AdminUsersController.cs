using System.ComponentModel.DataAnnotations;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Mappings;
using Gateway.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

[ApiController, Authorize(Roles = "administrator")]
[Route("api/v1/admin/users")]
public sealed class AdminUsersController(AccountService accounts, CurrentUser actor) : ControllerBase
{
    [HttpGet]
    public Task<JournalPage<AccountProfile>> List(string? q, string? role, string? status, Guid? cursor,
        CancellationToken ct, [Range(1, 100)] int limit = 20) =>
        accounts.ListAsync(actor, q, role, status, cursor, limit, ct);

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        (await accounts.GetAsync(actor, id, ct)).ToActionResult(HttpContext, Ok);

    [HttpPost]
    [ProducesResponseType<CreatedAccount>(201)]
    public async Task<IActionResult> CreateUser(CreateAccountInput input, CancellationToken ct) =>
        (await accounts.CreateAsync(actor, input, ct)).ToActionResult(HttpContext, value => StatusCode(201, value));

    [HttpPatch("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, PatchAccountInput input, CancellationToken ct) =>
        (await accounts.ChangeAsync(actor, id, AccountAction.Edit, input, ct)).ToActionResult(HttpContext, x => Ok(x.Profile));

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        (await accounts.ChangeAsync(actor, id, AccountAction.Delete, null, ct)).ToActionResult(HttpContext, _ => NoContent());

    [HttpPost("{id:guid}/reset-password")]
    [ProducesResponseType<ResetPasswordResult>(200)]
    public async Task<IActionResult> ResetUserPassword(Guid id, CancellationToken ct) =>
        (await accounts.ChangeAsync(actor, id, AccountAction.Reset, null, ct))
            .ToActionResult(HttpContext, x => Ok(new ResetPasswordResult(x.Password!)));
}
