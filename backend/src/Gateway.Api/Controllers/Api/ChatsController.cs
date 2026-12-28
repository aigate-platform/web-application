using System.ComponentModel.DataAnnotations;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

[ApiController]
[Route("api/v1/chats")]
public sealed class ChatsController(ChatService service, CurrentUser actor) : ControllerBase
{
    [HttpGet]
    public Task<JournalPage<ChatCard>> List([FromQuery(Name = "project_id")] Guid? projectId,
        Guid? cursor, CancellationToken ct, [Range(1, 100)] int limit = 20)
    {
        ValidateQuery();
        return service.ListAsync(actor, projectId, cursor, limit, ct);
    }

    [HttpGet("search")]
    public Task<JournalPage<ChatSearchHit>> Search([FromQuery, Required] string q,
        [FromQuery(Name = "project_id")] Guid? projectId, Guid? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20)
    {
        ValidateQuery();
        return service.SearchAsync(actor, q, projectId, cursor, limit, ct);
    }

    [HttpPost]
    [ProducesResponseType<ChatCard>(201)]
    public async Task<IActionResult> Create(CreateChatInput input, CancellationToken ct) =>
        StatusCode(201, await service.CreateAsync(actor, input, ct));

    [HttpGet("{id:guid}")]
    public Task<ChatCard> Get(Guid id, CancellationToken ct) => service.GetAsync(actor, id, ct);

    [HttpPatch("{id:guid}")]
    public Task<ChatCard> Rename(Guid id, RenameChatInput input, CancellationToken ct) =>
        service.RenameAsync(actor, id, input, ct);

    [HttpGet("{id:guid}/messages")]
    public Task<JournalPage<ChatMessage>> Messages(Guid id, Guid? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20)
    {
        ValidateQuery();
        return service.MessagesAsync(actor, id, cursor, limit, ct);
    }

    // Empty or repeated filters must not silently broaden a search or restart pagination.
    private void ValidateQuery()
    {
        if (Request.Query.Any(p => p.Value.Count != 1 || string.IsNullOrWhiteSpace(p.Value[0])))
            throw new BadHttpRequestException("Invalid chat query.");
    }
}
