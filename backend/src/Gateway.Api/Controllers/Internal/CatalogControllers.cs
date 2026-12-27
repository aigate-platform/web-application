using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Mappings;
using Gateway.Api.Services.Generation;
using Gateway.Api.Services.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Internal;

[ApiController]
[Authorize(AuthenticationSchemes = ServiceAuthenticationHandler.SchemeName)]
[Route("internal/v1/settings")]
public sealed class InternalSettingsController(GatewaySettingsService settings) : ControllerBase
{
    [HttpGet, ServiceOperation("settings")]
    public Task<InternalSettings> Get(CancellationToken ct) =>
        settings.InternalAsync(User.Identity?.Name == "Routing", ct);
}

[ApiController]
[Authorize(AuthenticationSchemes = ServiceAuthenticationHandler.SchemeName)]
[Route("internal/v1/models/{id:guid}")]
public sealed class InternalModelsController(ModelCatalogService catalog) : ControllerBase
{
    [HttpGet("connection"), ServiceOperation("models/connection")]
    public async Task<ActionResult<ModelConnection>> Connection(Guid id, CancellationToken ct)
    {
        var requests = Request.Headers["X-Request-Id"];
        var executions = Request.Headers["X-Execution-Id"];
        (Guid Request, Guid Execution)? job = null;
        if (requests.Count != 0 || executions.Count != 0)
        {
            if (requests.Count != 1 || executions.Count != 1 ||
                !Guid.TryParse(requests[0], out var request) || !Guid.TryParse(executions[0], out var execution))
                return ApiErrors.FromStatus(400).Result(HttpContext);
            job = (request, execution);
        }
        var result = await catalog.ConnectionAsync(id, job, ct);
        return result == null ? ApiErrors.FromStatus(404).Result(HttpContext) : Ok(result);
    }

    [HttpPost("availability"), ServiceOperation("models/availability")]
    public async Task<IActionResult> Availability(Guid id, [FromBody] JsonElement body, CancellationToken ct)
    {
        var input = AvailabilityObservation.Parse(body);
        if (!await catalog.ObserveAsync(id, input.ModelConfigVersion, input.Available, input.ObservedAt, ct))
            throw new GenerationConflictException();
        return Ok(new { accepted = true });
    }
}
