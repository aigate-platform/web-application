using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Gateway.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("health")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class HealthController(HealthCheckService healthChecks) : ControllerBase
{
    /// <summary>Проверить, отвечает ли процесс API.</summary>
    [HttpGet("live")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult Live() => Ok("Healthy");

    /// <summary>Проверить PostgreSQL, стартовые настройки и группы очередей Redis Q1 и Q3.</summary>
    [HttpGet("ready")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Ready(CancellationToken cancellationToken)
    {
        var report = await healthChecks.CheckHealthAsync(cancellationToken);
        return report.Status == HealthStatus.Healthy
            ? Ok("Healthy")
            : StatusCode(StatusCodes.Status503ServiceUnavailable, "Unhealthy");
    }
}
