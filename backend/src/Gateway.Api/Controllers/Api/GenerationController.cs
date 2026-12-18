using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Mappings;
using Gateway.Api.Services.Generation;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

[ApiController]
[Route("api/v1")]
public sealed class GenerationController(GenerationService service, CurrentUser user) : ControllerBase
{
    /// <summary>Принять сообщение и поставить генерацию в очередь.</summary>
    [HttpPost("chats/{id}/messages")]
    [ProducesResponseType<AcceptedMessage>(202)]
    public async Task<IActionResult> SendMessage(Guid id, [FromHeader(Name = "Idempotency-Key")] string key,
        [FromBody] MessageSend input, CancellationToken ct)
    {
        if (Request.Headers["Idempotency-Key"].Count != 1)
            return ApiErrors.FromStatus(400).Result(HttpContext);
        var result = await service.AcceptAsync(user.UserId, id, key, input, ct);
        return result.ToActionResult(HttpContext, accepted => StatusCode(202, accepted));
    }

    /// <summary>Получить текущий статус и доступный результат генерации.</summary>
    [HttpGet("requests/{id}")]
    [ProducesResponseType<RequestState>(200)]
    public async Task<IActionResult> GetRequest(Guid id, CancellationToken ct) =>
        (await service.GetAsync(user.UserId, id, ct)).ToActionResult(HttpContext, Ok);
}
