using System.Security.Cryptography;
using System.Text.Json;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Workers;

// Local Routing substitute. Only synthetic content goes into the simulated provider request.
internal sealed class LocalQ1Handler(LocalQ1Options options, ExecutionService execution, QuotaService quota,
    DlpCheckStore checks, FinalizationService finalization, IDbContextFactory<GatewayDbContext> factory)
{
    private static readonly TokenEstimate Estimate = new(3, 5);

    // True only after a committed terminal result. Timeout deliberately leaves the job pending.
    internal async Task<bool> RunAsync(Guid id, DateTime deadline, string worker, CancellationToken ct)
    {
        var claim = await execution.ClaimAsync(id, worker, ct);
        var run = claim.ExecutionId;
        Task<bool> Fail(string code) => finalization.FinishAsync(id, run, new("failed", ErrorCode: code), ct);

        if (deadline != claim.DeadlineAt) return await Fail("INVALID_QUEUE_PAYLOAD");
        try
        {
            var context = await execution.ContextAsync(id, run, ct);
            if (context.Models.Length == 0) return await Fail("MODEL_UNAVAILABLE");
            foreach (var model in context.Models)
            {
                if (!(await quota.CheckAsync(id, run, model.ModelId, Estimate, ct)).Eligible) continue;
                await execution.StageAsync(id, run, "masking", null, ct);
                var check = await StoreSyntheticCheckAsync(id, run, model, ct);
                await execution.StageAsync(id, run, "checking_quota", null, ct);
                var hold = await quota.ReserveAsync(id, run, model.ModelId, Estimate, ct);
                if (hold.ReservationId is not { } reservation) continue;
                var dispatch = await execution.DispatchAsync(id, run, new(model.ModelId, reservation,
                    check.CheckId, check.PayloadSha256!, [], context.SettingsVersion, model.ModelConfigVersion), ct);

                if (options.Mode == "timeout") return false;
                await execution.ObserveAsync(id, run, dispatch.DispatchId, "provider_responded", ct);
                var result = options.Mode == "error"
                    ? new FinalResult("failed", model.ModelId, dispatch.DispatchId, "provider_responded", ErrorCode: "MODEL_ERROR")
                    : new FinalResult("completed", model.ModelId, dispatch.DispatchId, "provider_responded",
                        "Тестовый ответ Q1. Запрос обработан локально.",
                        new(Estimate.InputTokens, Estimate.OutputTokens, "estimated"));
                return await finalization.FinishAsync(id, run, result, ct);
            }
            return await Fail("QUOTA_EXCEEDED");
        }
        catch (AccessDeniedException) { return await Fail("ACCESS_DENIED"); }
        catch (ConfigurationChangedException) { return await Fail("CONFIGURATION_CHANGED"); }
    }

    private async Task<CheckData> StoreSyntheticCheckAsync(Guid id, Guid run, ContextModel model, CancellationToken ct)
    {
        var body = JsonSerializer.SerializeToElement(new
        {
            model = model.ProviderModelId,
            messages = new[] { new { role = "user", content = "LOCAL_Q1_STUB" } },
            stream = false
        });
        var hash = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(body)));
        var check = new CheckData($"local-q1-{model.ModelId:N}", model.ModelId, "done", hash, body);
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await checks.StoreAsync(db, id, run, check, ct);
        await tx.CommitAsync(ct);
        return check;
    }
}
