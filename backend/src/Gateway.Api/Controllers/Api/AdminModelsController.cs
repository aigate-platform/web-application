using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Mappings;
using Gateway.Api.Services.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

[ApiController]
[Authorize(Roles = "administrator")]
[Route("api/v1/admin/models")]
public sealed class AdminModelsController(ModelCatalogService catalog, CurrentUser user) : ControllerBase
{
    [HttpGet]
    public Task<JournalPage<ModelAdmin>> List(CancellationToken ct, [FromQuery] Guid? cursor = null,
        [FromQuery, Range(1, 100)] int limit = 20) => catalog.ListAsync(cursor, limit, ct);

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ModelAdmin>> Get(Guid id, CancellationToken ct) =>
        await catalog.FindAsync(id, ct) is { } model ? Ok(model) : ApiErrors.FromStatus(404).Result(HttpContext);

    // Keep the original JSON until field validation so duplicate, missing and explicit null fields stay distinct.
    [HttpPost]
    [ProducesResponseType<ModelAdmin>(201)]
    public async Task<ActionResult<ModelAdmin>> Create([FromBody] JsonElement input, CancellationToken ct) =>
        StatusCode(201, await catalog.CreateAsync(user.UserId, input, ct));

    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<ModelAdmin>> Update(Guid id, [FromBody] JsonElement patch, CancellationToken ct) =>
        await catalog.UpdateAsync(user.UserId, id, patch, ct) is { } model
            ? Ok(model) : ApiErrors.FromStatus(404).Result(HttpContext);
}
