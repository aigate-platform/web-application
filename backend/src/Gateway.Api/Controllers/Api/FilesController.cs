using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Services;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Controllers.Api;

[ApiController, PeerErrors, Route("api/v1")]
public sealed class FilesController(FileServiceClient client, FileAccessService access, GatewayDbContext db,
    CurrentUser actor, JournalReader journal) : ControllerBase
{
    [HttpGet("files")]
    public async Task<FilePage> List([FromQuery(Name = "chat_id")] Guid? chat,
        [FromQuery(Name = "project_id")] Guid? project, string? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20)
    {
        if (chat.HasValue && project.HasValue) throw new PeerException(400);
        return await access.ListAsync(await access.ScopeAsync(chat, project, false, ct), cursor, limit, ct);
    }

    [HttpGet("knowledge")]
    public Task<FilePage> Knowledge(string? cursor, CancellationToken ct, [Range(1, 100)] int limit = 20) =>
        access.ListAsync(new("knowledge"), cursor, limit, ct);

    [HttpGet("files/{id:guid}")]
    public Task<FileCard> Get(Guid id, CancellationToken ct) => access.MetadataAsync(id, false, ct);

    [HttpGet("knowledge/{id:guid}")]
    public Task<FileCard> Document(Guid id, CancellationToken ct) => access.MetadataAsync(id, true, ct);

    [HttpPost("files"), Consumes("multipart/form-data")]
    public async Task<IActionResult> Upload(IFormFile file, [FromForm] string? metadata, CancellationToken ct)
    {
        metadata = await ReadMetadataAsync(Request.Form, metadata, ct);
        Guid id;
        try
        {
            using var doc = JsonDocument.Parse(metadata);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 1 ||
                !root.TryGetProperty("chat_id", out var chat) || chat.ValueKind != JsonValueKind.String ||
                !chat.TryGetGuid(out id)) throw new PeerException(400);
        }
        catch (JsonException) { throw new PeerException(400); }
        return await SaveAsync(file, await access.ScopeAsync(id, null, true, ct), ct);
    }

    internal static async Task<string> ReadMetadataAsync(IFormCollection form, string? value, CancellationToken ct)
    {
        // The browser serializes a JSON Blob as a file part with filename="blob".
        var parts = form.Files.GetFiles("metadata");
        if (parts.Count == 0 && form.Files.Count == 1 && form["metadata"].Count == 1 &&
            value is { Length: > 0 and <= 4096 }) return value;
        if (value != null || form.ContainsKey("metadata") || parts.Count != 1 || form.Files.Count != 2 ||
            parts[0].Length is <= 0 or > 4096 ||
            !string.Equals(parts[0].ContentType.Split(';')[0], "application/json", StringComparison.OrdinalIgnoreCase))
            throw new PeerException(400);
        using var reader = new StreamReader(parts[0].OpenReadStream());
        return await reader.ReadToEndAsync(ct);
    }

    [HttpPost("admin/knowledge"), Authorize(Roles = "administrator"), Consumes("multipart/form-data")]
    public Task<IActionResult> UploadKnowledge(IFormFile file, CancellationToken ct) => SaveAsync(file, null, ct);

    private async Task<IActionResult> SaveAsync(IFormFile file, FileScope? scope, CancellationToken ct)
    {
        if (scope == null && Request.Form.Files.Count != 1 || file.Length == 0 || string.IsNullOrWhiteSpace(Path.GetFileName(file.FileName)))
            throw new PeerException(400);
        if (file.Length > await db.GatewaySettings.Select(s => s.MaxFileBytes).SingleAsync(ct))
            throw new PeerException(413);
        var result = (await client.UploadAsync(file, actor.UserId, scope, ct)).Check();
        ValidateUploadScope(scope, result.Scope);
        var kind = scope == null ? "knowledge" : "file";
        await journal.AuditAsync(kind + ".upload", kind, result.FileId, await db.NowAsync(ct), ct);
        return StatusCode(201, result);
    }

    internal static void ValidateUploadScope(FileScope? requested, FileScope returned)
    {
        var expected = requested ?? new FileScope("knowledge");
        // A project file belongs to the project. File may omit the originating chat in its response.
        if (returned.Kind != expected.Kind || returned.ProjectId != expected.ProjectId ||
            (returned.Kind != "project" || returned.ChatId.HasValue) && returned.ChatId != expected.ChatId)
            throw new PeerException(503);
    }

    [HttpDelete("files/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await access.DeleteAsync(id, false, ct);
        return NoContent();
    }

    [HttpDelete("admin/knowledge/{id:guid}"), Authorize(Roles = "administrator")]
    public async Task<IActionResult> DeleteKnowledge(Guid id, CancellationToken ct)
    {
        await access.DeleteAsync(id, true, ct);
        return NoContent();
    }

    [HttpGet("files/{id:guid}/download")]
    public Task<IActionResult> Download(Guid id, CancellationToken ct) => OpenAsync(id, false, false, ct);

    [HttpGet("files/{id:guid}/preview")]
    public Task<IActionResult> Preview(Guid id, CancellationToken ct) => OpenAsync(id, true, false, ct);

    [HttpGet("knowledge/{id:guid}/download")]
    public Task<IActionResult> DownloadKnowledge(Guid id, CancellationToken ct) => OpenAsync(id, false, true, ct);

    private async Task<IActionResult> OpenAsync(Guid id, bool preview, bool knowledge, CancellationToken ct)
    {
        await access.MetadataAsync(id, knowledge, ct);
        var route = (knowledge ? "knowledge/" : "files/") + id + (preview ? "/preview" : "/download");
        return await client.StreamAsync(HttpContext, route, actor.UserId, preview, ct);
    }
}
