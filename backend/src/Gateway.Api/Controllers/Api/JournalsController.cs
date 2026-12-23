using Gateway.Api.Contracts;
using Gateway.Api.Mappings;
using Gateway.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

[ApiController]
[Authorize(Roles = "administrator,moderator")]
[Route("api/v1/security/incidents")]
public sealed class IncidentsController(JournalReader reader) : ControllerBase
{
    [HttpGet]
    public Task<JournalPage<IncidentSummary>> List([FromQuery] IncidentQuery query, CancellationToken ct) =>
        reader.IncidentsAsync(query, ct);

    [HttpGet("filter-options")]
    public Task<IncidentFilterOptions> Filters(CancellationToken ct) => reader.IncidentOptionsAsync(ct);

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<IncidentDetail>> Detail(Guid id, CancellationToken ct) =>
        await reader.IncidentAsync(id, ct) is { } detail ? Ok(detail) : ApiErrors.FromStatus(404).Result(HttpContext);

    [HttpGet("{id:guid}/chat")]
    public async Task<ActionResult<ServiceChat>> Chat(Guid id, CancellationToken ct)
    {
        var (found, chat) = await reader.IncidentChatAsync(id, ct);
        return chat != null ? Ok(chat) : ApiErrors.FromStatus(found ? 410 : 404).Result(HttpContext);
    }
}

[ApiController]
[Authorize(Roles = "administrator")]
[Route("api/v1/admin/chats")]
public sealed class AdminChatsController(JournalReader reader) : ControllerBase
{
    [HttpGet]
    public Task<JournalPage<ServiceChat>> List([FromQuery] ChatQuery query, CancellationToken ct) =>
        reader.ChatsAsync(query, ct);

    [HttpGet("filter-options")]
    public Task<AdminChatFilterOptions> Filters(CancellationToken ct) => reader.ChatOptionsAsync(ct);

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ServiceChat>> Detail(Guid id, CancellationToken ct) =>
        await reader.ChatAsync(id, ct) is { } chat ? Ok(chat) : ApiErrors.FromStatus(404).Result(HttpContext);
}
