using System.Text.Json.Serialization;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Mappings;
using Gateway.Api.Services.Generation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Internal;

[ApiController]
[Route("internal/v1")]
[Authorize(AuthenticationSchemes = ServiceAuthenticationHandler.SchemeName)]
public sealed class ExecutionController(ExecutionService work, QuotaService quota, AccessService access,
    FinalizationService finalization) : ControllerBase
{
    public sealed record Worker(string WorkerId);
    public sealed record Progress(string Stage, PublicNotice[]? Warnings);
    public sealed record Estimate(Guid RequestId, Guid ModelId, [property: JsonPropertyName("estimate")] TokenEstimate EstimateTokens);
    public sealed record Observation(Guid DispatchId, string Delivery);
    public sealed record Completion(string Status, Guid? ModelId, Guid? DispatchId, string? Delivery,
        string? Answer, GenerationUsage? Usage, ApiError? Error, PublicNotice[]? Warnings, SourceRef[]? Sources);

    private Guid Execution(Guid id)
    {
        var headers = Request.Headers;
        if (headers["X-Request-Id"].Count != 1 || headers["X-Execution-Id"].Count != 1 ||
            !Guid.TryParse(headers["X-Request-Id"], out var requestId) || requestId != id ||
            !Guid.TryParse(headers["X-Execution-Id"], out var execution))
            throw new BadHttpRequestException("Invalid execution headers.");
        return execution;
    }

    [HttpPost("access/check"), ServiceOperation("access/check")]
    public async Task<IActionResult> CheckAccess(AccessInput input, CancellationToken ct)
    {
        // B05 carries the execution in the body. If the caller repeats it in headers it must match.
        if (Request.Headers.ContainsKey("X-Request-Id") || Request.Headers.ContainsKey("X-Execution-Id"))
        {
            if (input.RequestId is not Guid id || Execution(id) != input.ExecutionId)
                throw new BadHttpRequestException("Inconsistent execution headers.");
        }
        return Ok(await access.CheckAsync(input, ct));
    }

    [HttpPost("requests/{id}/claim"), ServiceOperation("claim")]
    public async Task<IActionResult> Claim(Guid id, Worker input, CancellationToken ct) =>
        Ok(await work.ClaimAsync(id, input.WorkerId, ct));

    [HttpGet("requests/{id}/context"), ServiceOperation("context")]
    public async Task<IActionResult> Context(Guid id, CancellationToken ct) =>
        Ok(await work.ContextAsync(id, Execution(id), ct));

    [HttpPatch("requests/{id}/stage"), ServiceOperation("stage")]
    public async Task<IActionResult> Stage(Guid id, Progress input, CancellationToken ct)
    {
        await work.StageAsync(id, Execution(id), input.Stage, input.Warnings, ct);
        return Ok(new { accepted = true });
    }

    [HttpPost("quotas/check"), ServiceOperation("quotas/check")]
    public async Task<IActionResult> CheckQuota(Estimate input, CancellationToken ct) =>
        Ok(await quota.CheckAsync(input.RequestId, Execution(input.RequestId), input.ModelId, input.EstimateTokens, ct));

    [HttpPost("quotas/reserve"), ServiceOperation("quotas/reserve")]
    public async Task<IActionResult> Reserve(Estimate input, CancellationToken ct) =>
        Ok(await quota.ReserveAsync(input.RequestId, Execution(input.RequestId), input.ModelId, input.EstimateTokens, ct));

    /// <summary>Сохранить результат проверки DLP до разрешения вызова модели.</summary>
    [HttpPost("requests/{id}/dlp-events"), ServiceOperation("dlp-events")]
    public async Task<IActionResult> RecordDlpEvent(Guid id, DlpEventInput input,
        [FromServices] IDlpEventRecorder recorder, CancellationToken ct)
    {
        await recorder.RecordAsync(id, Execution(id), input, ct);
        return Ok(new { accepted = true });
    }

    [HttpPost("requests/{id}/dispatch"), ServiceOperation("dispatch")]
    public async Task<IActionResult> Dispatch(Guid id, DispatchInput input, CancellationToken ct) =>
        Ok(await work.DispatchAsync(id, Execution(id), input, ct));

    [HttpPost("requests/{id}/dispatch-observation"), ServiceOperation("dispatch-observation")]
    public async Task<IActionResult> Observe(Guid id, Observation input, CancellationToken ct)
    {
        await work.ObserveAsync(id, Execution(id), input.DispatchId, input.Delivery, ct);
        return Ok(new { accepted = true });
    }

    [HttpPost("requests/{id}/finalize"), ServiceOperation("finalize")]
    public async Task<IActionResult> FinalizeRequest(Guid id, Completion input, CancellationToken ct)
    {
        var execution = Execution(id);
        if (input.Status == "completed" && (input.Error != null || input.Usage is not
                { Kind: "actual" or "estimated", InputTokens: >= 0, OutputTokens: >= 0 }) ||
            input.Status == "failed" && input.Error == null)
            return ApiErrors.FromStatus(400).Result(HttpContext);
        return Ok(await finalization.FinishAndReadAsync(id, execution, new(input.Status, input.ModelId, input.DispatchId,
            input.Delivery, input.Answer, input.Usage, input.Error?.Code, input.Warnings, input.Sources), ct));
    }
}
