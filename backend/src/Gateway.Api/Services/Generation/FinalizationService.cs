using System.Security.Cryptography;
using System.Text.Json;
using Gateway.Api.Contracts;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Generation;

public sealed record FinalResult(string Status, Guid? ModelId = null, Guid? DispatchId = null,
    string? Delivery = null, string? Answer = null, GenerationUsage? Usage = null, string? ErrorCode = null,
    PublicNotice[]? Warnings = null, SourceRef[]? Sources = null);

public sealed class FinalizationService(IDbContextFactory<GatewayDbContext> factory, RequestFingerprint fingerprints,
    ILogger<FinalizationService>? logger = null, IndexingService? indexing = null)
{
    public Task<bool> FinishAsync(Guid requestId, Guid executionId, FinalResult result, CancellationToken ct) =>
        CloseAsync(requestId, executionId, result, ct);

    internal Task<bool> RejectAsync(Guid id, CancellationToken ct, string reason = "QUEUE_UNAVAILABLE") =>
        CloseAsync(id, null, new FinalResult("failed", ErrorCode: reason), ct);

    internal Task<bool> ExpireAsync(Guid id, CancellationToken ct) =>
        CloseAsync(id, null, new FinalResult("failed", ErrorCode: "DEADLINE_EXCEEDED"), ct);

    private async Task<bool> CloseAsync(Guid id, Guid? execution, FinalResult result, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Match the access mutation lock order, including for soft-deleted chats.
        await db.LockAccessAsync(ct);
        var chat = await db.Chats.FromSql($"""
            SELECT * FROM backend.chats WHERE id = (SELECT chat_id FROM backend.requests WHERE id = {id}) FOR UPDATE
            """).SingleOrDefaultAsync(ct);
        var locked = await db.LockRequestAsync(id, ct);
        if (locked is null)
        {
            if (execution.HasValue) throw new GenerationConflictException();
            return false;
        }
        var (request, receipt) = locked;
        if (chat == null || chat.Id != request.ChatId) throw new GenerationConflictException();
        var digest = fingerprints.Hash("finalize", new { id, execution, result });
        if (request.Status is "completed" or "failed")
        {
            if (execution is null) return false;
            if (request.FinalizeFingerprint is null ||
                !CryptographicOperations.FixedTimeEquals(request.FinalizeFingerprint, digest))
                throw new GenerationConflictException();
            return false;
        }

        if (execution.HasValue && (execution != request.ExecutionId || request.Status != "processing"))
            throw new GenerationConflictException();
        var timeout = execution is null && result.ErrorCode == "DEADLINE_EXCEEDED";
        if (!timeout && execution is null && request.Status != "queued") return false;

        var success = result.Status == "completed";
        if (result.Status is not ("failed" or "completed") ||
            (!success && (string.IsNullOrWhiteSpace(result.ErrorCode) || result.Answer is not null)) ||
            result.Usage is { InputTokens: < 0 } or { OutputTokens: < 0 } ||
            result.Usage is { Kind: not ("actual" or "estimated" or "unknown") } ||
            (result.Usage is { Kind: "actual" } && (result.Usage.InputTokens is null || result.Usage.OutputTokens is null)))
            throw new GenerationConflictException();

        var hold = await db.QuotaReservations.SingleOrDefaultAsync(r => r.RequestId == id, ct);
        if (success && (hold is null || result.ModelId != hold.ModelId || string.IsNullOrWhiteSpace(result.Answer) ||
            request.DispatchId is null || result.DispatchId != request.DispatchId || result.Delivery != "provider_responded"))
            throw new GenerationConflictException();
        if (execution.HasValue && ((result.DispatchId.HasValue && result.DispatchId != request.DispatchId) ||
            (result.ModelId.HasValue && hold is not null && hold.ModelId != result.ModelId) ||
            (result.Delivery != null && (request.DispatchId is null ||
                request.Delivery != null && request.Delivery != result.Delivery))))
            throw new GenerationConflictException();

        if (result.Delivery is not (null or "not_sent" or "attempted_unknown" or "provider_responded") ||
            result.ErrorCode is { } code && (code.Length > 96 || code.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')))
            throw new GenerationConflictException();
        if (result.Sources is { } sources)
        {
            var recorded = await db.RequestSources.Where(s => s.RequestId == id).OrderBy(s => s.Ordinal).ToArrayAsync(ct);
            if (sources.Length != recorded.Length) throw new GenerationConflictException();
            for (var i = 0; i < sources.Length; i++)
            {
                var source = sources[i];
                var row = recorded[i];
                if (source is null || source.SourceId != row.SourceId || source.Kind != row.SourceKind ||
                    source.Version != row.Version || source.ChatId != row.ChatId || source.ProjectId != row.ProjectId ||
                    !SameLocator(source.Locator, row.Locator)) throw new GenerationConflictException();
            }
        }
        var usage = result.Usage;
        var input = usage?.InputTokens ?? (success ? hold!.InputEstimate : (long?)null);
        var output = usage?.OutputTokens ?? (success ? hold!.OutputEstimate : (long?)null);
        var charged = success ? checked(input!.Value + output!.Value) : 0L;
        if (hold is not null)
        {
            if (hold.State != "active") throw new GenerationConflictException();
            var limits = await db.LockLimitsAsync(receipt.ActorId, hold.ModelId, hold.ModelId, ct);
            var items = await QuotaService.ItemsAsync(db, hold, receipt.ActorId, receipt.AcceptedAt, ct);
            foreach (var (bucket, item) in items)
            {
                bucket.ReservedTokens -= item.ReservedTokens;
                bucket.UsedTokens = checked(bucket.UsedTokens + charged);
            }
            if (charged > 0 && limits.Length == 1)
                await QuotaService.WarnAsync(db, limits[0], items.Select(pair => pair.Bucket).ToArray(), ct);
        }

        // Re-evaluate the absolute deadline after waiting on all row locks.
        var now = await db.NowAsync(ct);
        if (timeout && now < request.DeadlineAt) return false;
        if (execution.HasValue && now >= request.DeadlineAt) throw new GenerationConflictException();
        if (hold is not null)
        {
            hold.State = success ? "settled" : "released";
            hold.ClosedAt = now;
        }
        IndexJob? index = null;
        if (success)
        {
            var answer = new Message { Id = Guid.NewGuid(), RequestId = id, ChatId = request.ChatId, Role = "assistant",
                ModelId = hold!.ModelId, Text = result.Answer!, CreatedAt = now };
            if (indexing != null && chat is { DeletedAt: null }) index = IndexingService.Register(answer, now);
            db.Messages.Add(answer);
        }

        request.Status = receipt.Status = result.Status;
        request.UpdatedAt = now;
        receipt.FinishedAt = now;
        request.FinalizeFingerprint = digest;
        request.Stage = null;
        request.ErrorCode = success ? null : result.ErrorCode;
        request.Delivery ??= result.Delivery;
        if (result.Warnings is not null)
            request.Warnings = JsonSerializer.Serialize(result.Warnings, JsonSerializerOptions.Web);
        receipt.ModelId = hold?.ModelId ?? result.ModelId ?? receipt.ModelId;
        receipt.Attempted = request.Delivery is "attempted_unknown" or "provider_responded";
        receipt.UsageKind = input is null || output is null ? "unknown" :
            usage?.Kind == "actual" ? "actual" : success ? "estimated" : usage?.Kind ?? "unknown";
        receipt.InputTokens = input;
        receipt.OutputTokens = output;
        receipt.ChargedTokens = charged;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        if (index != null) indexing!.AfterCommit(index);
        return true;
    }

    private static bool SameLocator(JsonElement? supplied, string? stored)
    {
        // PostgreSQL jsonb may reorder keys. Compare the locator values, not the serialized text.
        if (stored == null) return supplied == null;
        return supplied is { } location && JsonElement.DeepEquals(location, JsonSerializer.Deserialize<JsonElement>(stored));
    }

    public async Task<object> FinishAndReadAsync(Guid id, Guid execution, FinalResult result, CancellationToken ct)
    {
        await FinishAsync(id, execution, result, ct);
        await using var db = await factory.CreateDbContextAsync(ct);
        var receipt = await db.RequestAccounting.AsNoTracking().SingleAsync(a => a.RequestId == id, ct);
        if (receipt.Status != "completed")
            return new { RequestId = id, receipt.Status, QuotaCharged = receipt.ChargedTokens };
        var messageId = await db.Messages.Where(m => m.RequestId == id && m.Role == "assistant")
            .Select(m => m.Id).SingleAsync(ct);
        return new { RequestId = id, receipt.Status, QuotaCharged = receipt.ChargedTokens, MessageId = messageId };
    }

    public async Task<int> SweepAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = await db.NowAsync(ct);
        var overdue = await db.Requests.Where(r => (r.Status == "queued" || r.Status == "processing") &&
            r.DeadlineAt <= now).OrderBy(r => r.DeadlineAt).ThenBy(r => r.Id).Take(100).Select(r => r.Id).ToArrayAsync(ct);
        var count = 0;
        foreach (var id in overdue)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (await ExpireAsync(id, ct)) count++;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // ExpireAsync owns a fresh context and transaction. Retry only this row next pass.
                logger?.LogError("Generation expiry failed: {Type}", ex.GetType().Name);
            }
        }
        return count;
    }
}
