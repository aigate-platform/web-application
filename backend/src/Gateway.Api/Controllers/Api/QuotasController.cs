using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Mappings;
using Gateway.Api.Services.Generation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

[ApiController, Authorize]
[Route("api/v1/me/quotas")]
public sealed class QuotasController(QuotaService quotas, CurrentUser user) : ControllerBase
{
    [HttpGet]
    public Task<QuotaList> GetMyQuotas(CancellationToken ct) => quotas.ListMineAsync(user.UserId, ct);
}

[ApiController, Authorize(Roles = "administrator")]
[Route("api/v1/admin/users/{id:guid}/quotas")]
public sealed class AdminQuotasController(QuotaService quotas, CurrentUser user) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<QuotaList>> GetUserQuotas(Guid id, CancellationToken ct) =>
        await quotas.ListForAdminAsync(user.UserId, id, ct) is { } result
            ? Ok(result) : ApiErrors.FromStatus(404).Result(HttpContext);

    [HttpPut("{model_id:guid}")]
    public async Task<ActionResult<ModelQuota>> SetUserQuota(Guid id, [FromRoute(Name = "model_id")] Guid modelId,
        QuotaLimits input, CancellationToken ct) =>
        await quotas.SetAsync(user.UserId, id, modelId, input, ct) is { } periods
            ? Ok(new ModelQuota(modelId, periods)) : ApiErrors.FromStatus(404).Result(HttpContext);

    [HttpPost("reset")]
    public async Task<ActionResult<ModelQuota>> ResetUserQuota(Guid id, QuotaReset input, CancellationToken ct) =>
        await quotas.ResetAsync(user.UserId, id, input.ModelId, input.Periods, ct) is { } periods
            ? Ok(new ModelQuota(input.ModelId, periods)) : ApiErrors.FromStatus(404).Result(HttpContext);
}
