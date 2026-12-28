using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Mappings;
using Gateway.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Gateway.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(AuthService auth) : ControllerBase
{
    [AllowAnonymous, HttpPost("login")]
    [EnableRateLimiting(Extensions.SessionExtensions.LoginPolicy)]
    [ProducesResponseType<ApiError>(429)]
    [ProducesResponseType<SessionResponse>(200)]
    public async Task<IActionResult> Login(LoginInput input, CancellationToken ct) =>
        Issue(await auth.LoginAsync(input, ct));

    [HttpGet("me")]
    [ProducesResponseType<SessionResponse>(200)]
    public async Task<IActionResult> Me([FromServices] CurrentUser actor, CancellationToken ct)
    {
        var profile = await auth.MeAsync(actor, Request.Cookies[SessionTokens.CookieName]!, ct);
        return profile == null ? ApiErrors.FromStatus(401).Result(HttpContext) : Ok(profile);
    }

    [HttpPost("password")]
    [ProducesResponseType<SessionResponse>(200)]
    public async Task<IActionResult> ChangePassword(PasswordChangeInput input, [FromServices] CurrentUser actor, CancellationToken ct)
    {
        if (input.NewPassword.EnumerateRunes().Count() < 12 || input.NewPassword == input.CurrentPassword)
            return ApiErrors.FromStatus(422).Result(HttpContext);
        return Issue(await auth.ChangeAsync(actor, input, ct));
    }

    [HttpPost("logout")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> Logout([FromServices] CurrentUser actor, CancellationToken ct)
    {
        await auth.LogoutAsync(actor, ct);
        SessionTokens.ClearCookie(Response);
        return NoContent();
    }

    private IActionResult Issue(AuthService.Issued? result)
    {
        if (result == null) return ApiErrors.FromService(ServiceError.InvalidCredentials).Result(HttpContext);
        SessionTokens.SetCookie(Response, result.Cookie, result.Body.ExpiresAt);
        return Ok(result.Body);
    }
}
