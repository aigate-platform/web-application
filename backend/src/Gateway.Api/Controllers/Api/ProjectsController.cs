using System.ComponentModel.DataAnnotations;
using Gateway.Api.Contracts;
using Gateway.Api.Services.Projects;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

[ApiController, Authorize]
[Route("api/v1/projects")]
public sealed class ProjectsController(ProjectService projects) : ControllerBase
{
    [HttpGet]
    public Task<JournalPage<ProjectCard>> ListProjects(Guid? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20)
    {
        ValidatePage();
        return projects.ListAsync(cursor, limit, ct);
    }

    [HttpPost]
    [ProducesResponseType<ProjectCard>(201)]
    public async Task<IActionResult> CreateProject(ProjectTitleInput input, CancellationToken ct) =>
        StatusCode(201, await projects.CreateAsync(input.Title, ct));

    [HttpGet("{id:guid}")]
    public Task<ProjectCard> GetProject(Guid id, CancellationToken ct) => projects.GetAsync(id, ct);

    [HttpPatch("{id:guid}")]
    public Task<ProjectCard> RenameProject(Guid id, ProjectTitleInput input, CancellationToken ct) =>
        projects.RenameAsync(id, input.Title, ct);

    // DELETE /projects/{id} is handled by LifecycleController together with chat retention.
    [HttpGet("{id:guid}/members")]
    public Task<JournalPage<MemberCard>> ListMembers(Guid id, Guid? cursor, CancellationToken ct,
        [Range(1, 100)] int limit = 20)
    {
        ValidatePage();
        return projects.ListMembersAsync(id, cursor, limit, ct);
    }

    [HttpPatch("{id:guid}/members/{user_id:guid}")]
    public Task<MemberCard> ChangeMemberRole(Guid id, [FromRoute(Name = "user_id")] Guid memberId,
        MemberRoleInput input, CancellationToken ct) => projects.ChangeRoleAsync(id, memberId, input.Role, ct);

    [HttpDelete("{id:guid}/members/{user_id:guid}")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> RemoveMember(Guid id, [FromRoute(Name = "user_id")] Guid memberId,
        CancellationToken ct)
    {
        await projects.RemoveAsync(id, memberId, ct);
        return NoContent();
    }

    private void ValidatePage()
    {
        if (Request.Query.Any(p => p.Value.Count != 1 || string.IsNullOrWhiteSpace(p.Value[0])))
            throw new BadHttpRequestException("Invalid pagination.");
    }
}
