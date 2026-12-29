using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

public sealed record Catalog<T>(T[] Items);
public sealed record Skill(Guid SkillId, string Name, string Text,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description);
public sealed record Rule(string RuleId, string Source, bool Enabled, JsonElement Definition);

internal static class CatalogInput
{
    public static JsonElement Validate(JsonElement body, bool rule, bool create)
    {
        if (body.ValueKind != JsonValueKind.Object) throw new PeerException(400);
        var fields = new HashSet<string>();
        foreach (var p in body.EnumerateObject())
        {
            if (!fields.Add(p.Name)) throw new PeerException(400);
            var valid = (rule, p.Name) switch
            {
                (true, "definition") => p.Value.ValueKind == JsonValueKind.Object,
                (true, "enabled") => !create && p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                (false, "name") => p.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.Value.GetString()),
                (false, "text" or "description") => p.Value.ValueKind == JsonValueKind.String,
                _ => false
            };
            if (!valid) throw new PeerException(400);
        }
        if (fields.Count == 0 || create && (rule ? !fields.Contains("definition") :
            !fields.Contains("name") || !fields.Contains("text"))) throw new PeerException(400);
        return body;
    }
}

[ApiController, PeerErrors, Route("api/v1/skills")]
public sealed class SkillsController(FileServiceClient client, CurrentUser actor) : ControllerBase
{
    [HttpGet]
    public async Task<JournalPage<Skill>> List(Guid? cursor, CancellationToken ct, [Range(1, 100)] int limit = 20)
    {
        var catalog = await client.ReadAsync<Catalog<Skill>>(HttpMethod.Get, "skills", actor.UserId, null, ct);
        var all = catalog.Items ?? throw new PeerException(503);
        var page = all.Where(i => !cursor.HasValue || i.SkillId.CompareTo(cursor.Value) > 0)
            .OrderBy(i => i.SkillId).Take(limit + 1).ToArray();
        return new(page.Take(limit).ToArray(), page.Length > limit ? page[limit - 1].SkillId : null);
    }

    [HttpPost]
    public async Task<IActionResult> Create(JsonElement body, CancellationToken ct) =>
        StatusCode(201, await client.ReadAsync<Skill>(HttpMethod.Post, "skills", actor.UserId,
            ServiceClient.Json(CatalogInput.Validate(body, false, true)), ct));

    [HttpGet("{id:guid}")]
    public Task<Skill> Get(Guid id, CancellationToken ct) =>
        client.ReadAsync<Skill>(HttpMethod.Get, $"skills/{id}", actor.UserId, null, ct);

    [HttpPatch("{id:guid}")]
    public Task<Skill> Patch(Guid id, JsonElement body, CancellationToken ct) =>
        client.ReadAsync<Skill>(HttpMethod.Patch, $"skills/{id}", actor.UserId,
            ServiceClient.Json(CatalogInput.Validate(body, false, false)), ct);

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (!(await client.ReadAsync<Acknowledgement>(HttpMethod.Delete, $"skills/{id}", actor.UserId, null, ct)).Accepted)
            throw new PeerException(503);
        return NoContent();
    }
}

[ApiController, PeerErrors, Authorize(Roles = "administrator"), Route("api/v1/admin/dlp/rules")]
public sealed class AdminRulesController(DlpServiceClient client, GatewayDbContext db, JournalReader journal) : ControllerBase
{
    private const string RoutePrefix = "dlp/rules";
    private static string PathFor(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id is "." or ".." || id.IndexOfAny(['/', '\\', '?', '#']) >= 0)
            throw new PeerException(400);
        return RoutePrefix + "/" + Uri.EscapeDataString(id);
    }

    [HttpGet]
    public Task<Catalog<Rule>> List(CancellationToken ct) =>
        client.ReadAsync<Catalog<Rule>>(HttpMethod.Get, RoutePrefix, null, null, ct);

    [HttpPost]
    public async Task<IActionResult> Create(JsonElement body, CancellationToken ct)
    {
        var rule = await client.ReadAsync<Rule>(HttpMethod.Post, RoutePrefix, null,
            ServiceClient.Json(CatalogInput.Validate(body, true, true)), ct);
        await journal.RecordAsync("rule.create", "rule", rule.RuleId, await db.NowAsync(ct), ct);
        return StatusCode(201, rule);
    }

    [HttpPatch("{id}")]
    public async Task<Rule> Patch(string id, JsonElement body, CancellationToken ct)
    {
        var rule = await client.ReadAsync<Rule>(HttpMethod.Patch, PathFor(id), null,
            ServiceClient.Json(CatalogInput.Validate(body, true, false)), ct);
        await journal.RecordAsync("rule.update", "rule", id, await db.NowAsync(ct), ct);
        return rule;
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        if (!(await client.ReadAsync<Acknowledgement>(HttpMethod.Delete, PathFor(id), null, null, ct)).Accepted)
            throw new PeerException(503);
        await journal.RecordAsync("rule.delete", "rule", id, await db.NowAsync(ct), ct);
        return NoContent();
    }
}
