using Gateway.Api.Auth;
using Gateway.Api.Services.Generation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Internal;

[ApiController]
[Route("internal/v1/sources/messages")]
[Authorize(AuthenticationSchemes = ServiceAuthenticationHandler.SchemeName)]
public sealed class SourcesController(IndexingService indexing) : ControllerBase
{
    [HttpPost("read"), ServiceOperation("sources/messages/read")]
    public async Task<IActionResult> Read(ReadSource input, CancellationToken ct) =>
        Ok(await indexing.ReadAsync(input, ct));

    [HttpPatch("{id:guid}/index-status"), ServiceOperation("sources/messages/index-status")]
    public async Task<IActionResult> Status(Guid id, IndexStatus input, CancellationToken ct)
    {
        await indexing.SetStatusAsync(id, input, ct);
        return Ok(new { accepted = true });
    }
}
