using Gateway.Api.Auth;
using Gateway.Api.Services.Generation;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

[ApiController]
[Route("api/v1")]
public sealed class LifecycleController(LifecycleService service, CurrentUser user) : ControllerBase
{
    [HttpDelete("chats/{id:guid}")]
    public Task<Deleted> DeleteChat(Guid id, CancellationToken ct) => service.HideAsync(user.UserId, id, false, ct);

    [HttpDelete("projects/{id:guid}")]
    public Task<Deleted> DeleteProject(Guid id, CancellationToken ct) => service.HideAsync(user.UserId, id, true, ct);
}
