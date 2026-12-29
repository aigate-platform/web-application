using System.ComponentModel.DataAnnotations;
using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

[ApiController, PeerErrors, Route("api/v1")]
public sealed class InvestigationController(InvestigationService service) : ControllerBase
{
    [HttpGet("security/incidents/{id:guid}/messages"), Authorize(Roles = "administrator,moderator")]
    public Task<JournalPage<ChatMessage>> IncidentMessages(Guid id, Guid? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20) => service.MessagesAsync(id, true, cursor, limit, ct);

    [HttpGet("security/incidents/{id:guid}/context"), Authorize(Roles = "administrator,moderator")]
    public Task<ContextPage> IncidentContext(Guid id, string? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20) => service.ContextAsync(id, true, cursor, limit, ct);

    [HttpGet("security/incidents/{id:guid}/files"), Authorize(Roles = "administrator,moderator")]
    public Task<FilePage> IncidentFiles(Guid id, string? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20) => service.FilesAsync(id, true, cursor, limit, ct);

    [HttpGet("security/incidents/{id:guid}/files/{file_id:guid}/preview"), Authorize(Roles = "administrator,moderator")]
    public Task<IActionResult> IncidentPreview(Guid id, [FromRoute(Name = "file_id")] Guid file, CancellationToken ct) =>
        service.OpenAsync(HttpContext, file, id, true, ct);

    [HttpGet("security/incidents/{id:guid}/files/{file_id:guid}/download"), Authorize(Roles = "administrator,moderator")]
    public Task<IActionResult> IncidentDownload(Guid id, [FromRoute(Name = "file_id")] Guid file, CancellationToken ct) =>
        service.OpenAsync(HttpContext, file, id, false, ct);

    [HttpGet("admin/chats/{id:guid}/messages"), Authorize(Roles = "administrator")]
    public Task<JournalPage<ChatMessage>> AdminMessages(Guid id, Guid? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20) => service.MessagesAsync(id, false, cursor, limit, ct);

    [HttpGet("admin/requests/{id:guid}/context"), Authorize(Roles = "administrator")]
    public Task<ContextPage> AdminContext(Guid id, string? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20) => service.ContextAsync(id, false, cursor, limit, ct);

    [HttpGet("admin/chats/{id:guid}/files"), Authorize(Roles = "administrator")]
    public Task<FilePage> AdminFiles(Guid id, string? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20) => service.FilesAsync(id, false, cursor, limit, ct);

    [HttpGet("admin/users/{id:guid}/files"), Authorize(Roles = "administrator")]
    public Task<FilePage> AdminPersonal(Guid id, string? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20) => service.PersonalAsync(id, cursor, limit, ct);

    [HttpGet("admin/files/{id:guid}/preview"), Authorize(Roles = "administrator")]
    public Task<IActionResult> AdminPreview(Guid id, CancellationToken ct) =>
        service.OpenAsync(HttpContext, id, null, true, ct);

    [HttpGet("admin/files/{id:guid}/download"), Authorize(Roles = "administrator")]
    public Task<IActionResult> AdminDownload(Guid id, CancellationToken ct) =>
        service.OpenAsync(HttpContext, id, null, false, ct);
}
