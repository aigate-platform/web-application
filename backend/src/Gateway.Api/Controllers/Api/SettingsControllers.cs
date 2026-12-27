using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Services.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

[ApiController]
[Authorize(Roles = "administrator")]
[Route("api/v1/admin/settings")]
public sealed class AdminSettingsController(GatewaySettingsService settings, CurrentUser user) : ControllerBase
{
    [HttpGet]
    public Task<AdminSettings> Get(CancellationToken ct) => settings.AdminAsync(ct);

    [HttpPatch]
    public Task<AdminSettings> Update([FromBody] JsonElement patch, CancellationToken ct) =>
        settings.UpdateAsync(user.UserId, patch, ct);
}

[ApiController]
[Route("api/v1/settings/client")]
public sealed class ClientSettingsController(GatewaySettingsService settings) : ControllerBase
{
    [HttpGet]
    public Task<ClientSettings> Get(CancellationToken ct) => settings.ClientAsync(ct);
}
