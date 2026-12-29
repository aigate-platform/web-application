using System.Security.Cryptography;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Generation;

public sealed class RequestFingerprint(byte[] key)
{
    internal byte[] Hash<T>(string purpose, T payload) =>
        HMACSHA256.HashData(key, JsonSerializer.SerializeToUtf8Bytes(new { purpose, payload }));
}

public sealed class GenerationService(IDbContextFactory<GatewayDbContext> factory, RequestFingerprint fingerprints,
    IGenerationQueue queue, FinalizationService finalization, IFileBinding binding, IndexingService? indexing = null,
    SourceFileClient? sourceFiles = null, TimeProvider? clock = null)
{
    private static string Status(GenerationRequest request) =>
        request.Status == "processing" ? request.Stage ?? "preparing" : request.Status;

    public async Task<ServiceResult<AcceptedMessage>> AcceptAsync(Guid actor, Guid chatId, string key,
        MessageSend input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 128 || string.IsNullOrWhiteSpace(input.Text) ||
            input.Model is not ({ Mode: "auto", ModelId: null } or { Mode: "manual", ModelId: not null }) ||
            input.FileIds is null || input.SkillIds is null ||
            input.FileIds.Contains(Guid.Empty) || input.SkillIds.Contains(Guid.Empty) ||
            input.FileIds.Distinct().Count() != input.FileIds.Length ||
            input.SkillIds.Distinct().Count() != input.SkillIds.Length)
            return new ServiceResult<AcceptedMessage>.Failure(ServiceError.InvalidRequest);

        var digest = fingerprints.Hash("idempotency", key);
        var fingerprint = fingerprints.Hash("message", new { chatId, input });
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var access = await ChatAccessService.ResolveAsync(db, actor, chatId, ct);
        if (access is not { CanWrite: true })
            return new ServiceResult<AcceptedMessage>.Failure(ServiceError.Forbidden);

        var old = await db.RequestAccounting.AsNoTracking().SingleOrDefaultAsync(
            a => a.ActorId == actor && a.IdempotencyDigest == digest, ct);
        if (old is not null)
        {
            if (!CryptographicOperations.FixedTimeEquals(old.PayloadFingerprint, fingerprint))
                return new ServiceResult<AcceptedMessage>.Failure(ServiceError.IdempotencyConflict);
            var prior = await db.Requests.SingleOrDefaultAsync(r => r.Id == old.RequestId && r.ChatId == chatId, ct);
            if (prior is null) return new ServiceResult<AcceptedMessage>.Failure(ServiceError.NotFound);
            var messageId = await db.Messages.Where(m => m.RequestId == prior.Id && m.Role == "user")
                .Select(m => m.Id).SingleAsync(ct);
            return new ServiceResult<AcceptedMessage>.Success(
                new(prior.Id, messageId, chatId, Status(prior), old.AcceptedAt));
        }

        if (input.FileIds.Length > 0)
        {
            var limit = await db.GatewaySettings.Select(s => s.MaxAttachments).SingleAsync(ct);
            if (input.FileIds.Length > limit || await db.FileAccessRevocations.AnyAsync(
                    r => input.FileIds.Contains(r.FileId) && (r.ChatId == null || r.ChatId == chatId), ct))
                return new ServiceResult<AcceptedMessage>.Failure(ServiceError.ValidationError);
        }
        if (await db.Requests.AnyAsync(r => r.ChatId == chatId &&
            (r.Status == "queued" || r.Status == "processing"), ct))
            return new ServiceResult<AcceptedMessage>.Failure(ServiceError.ChatBusy);
        var chosen = input.Model.ModelId;
        if (!await db.Models.AnyAsync(m => m.Enabled && m.Available && (chosen == null || m.Id == chosen), ct))
            return new ServiceResult<AcceptedMessage>.Failure(ServiceError.ValidationError);

        var now = await db.NowAsync(ct);
        var requestId = Guid.NewGuid();
        var message = new Message { Id = Guid.NewGuid(), Role = "user", ChatId = chatId, RequestId = requestId,
            AuthorId = actor, AuthorLabel = access.ActorLabel, Text = input.Text, CreatedAt = now };
        var job = new GenerationRequest { Id = requestId, ChatId = chatId, Status = "queued", DeadlineAt = now.AddSeconds(600),
            UpdatedAt = now, SelectionMode = input.Model.Mode, SelectedModelId = chosen, SelectedSkillIds = input.SkillIds };
        db.RequestAccounting.Add(new RequestAccounting { ActorId = actor, RequestId = requestId, Status = "queued",
            IdempotencyDigest = digest, PayloadFingerprint = fingerprint, AcceptedAt = now, ModelId = chosen });
        db.Requests.Add(job);
        db.Messages.Add(message);
        for (var i = 0; i < input.FileIds.Length; i++)
            db.RequestFiles.Add(new RequestFile { RequestId = requestId, FileId = input.FileIds[i], Ordinal = i });
        access.Chat.UpdatedAt = now;
        var index = indexing == null ? null : IndexingService.Register(message, now);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        if (index != null) indexing!.AfterCommit(index);

        // A lost client connection cannot cancel a request already committed to PostgreSQL.
        var project = access.Chat.ProjectId;
        if ((input.FileIds.Length > 0 || input.SkillIds.Length > 0) &&
            !await binding.BindAsync(requestId, actor, chatId, new(project.HasValue ? "project" : "personal", chatId, project),
                input.FileIds, input.SkillIds))
        {
            await finalization.RejectAsync(requestId, CancellationToken.None, "FILE_BIND_FAILED");
            return new ServiceResult<AcceptedMessage>.Success(new(requestId, message.Id, chatId, "failed", now));
        }
        if (await queue.PublishAsync(requestId, job.DeadlineAt) == PublishOutcome.Rejected)
        {
            await finalization.RejectAsync(requestId, CancellationToken.None);
            return new ServiceResult<AcceptedMessage>.Success(new(requestId, message.Id, chatId, "failed", now));
        }
        return new ServiceResult<AcceptedMessage>.Success(new(requestId, message.Id, chatId, "queued", now));
    }

    public Task<ServiceResult<RequestState>> GetAsync(CurrentUser user, Guid requestId, CancellationToken ct) =>
        AnswerSources.ReadAsync(user.UserId, sourceFiles, sources => ReadRequestAsync(user, requestId, sources, ct), ct);

    private async Task<ServiceResult<RequestState>> ReadRequestAsync(CurrentUser user, Guid requestId,
        AnswerSources sources, CancellationToken ct)
    {
        var actor = user.UserId;
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var session = await new SessionRepository(db).ProfileAsync(actor, user.SessionId,
            (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime, ct);
        if (session == null || session.User.MustChangePassword) throw new AccessDeniedException();
        var chatId = await db.Requests.Where(r => r.Id == requestId).Select(r => (Guid?)r.ChatId).SingleOrDefaultAsync(ct);
        if (!chatId.HasValue || await ChatAccessService.ResolveAsync(db, actor, chatId.Value, ct) is not { } access)
            return new ServiceResult<RequestState>.Failure(ServiceError.NotFound);

        var (job, receipt) = await db.LockRequestAsync(requestId, ct) ?? throw new GenerationConflictException();
        var messages = await db.Messages.AsNoTracking().Where(m => m.RequestId == requestId).ToArrayAsync(ct);
        var question = messages.Single(m => m.Role == "user");
        var warnings = JsonSerializer.Deserialize<PublicNotice[]>(job.Warnings, JsonSerializerOptions.Web) ?? [];
        AnswerMessage? answer = null;
        GenerationUsage? usage = null;
        PublicNotice? error = null;
        if (job.Status == "completed")
        {
            var row = messages.Single(m => m.Role == "assistant");
            var links = await sources.LoadAsync(db, access.Chat, [requestId], ct);
            answer = new AnswerMessage(row.Id, row.ChatId, requestId, row.Text, row.ModelId!.Value, row.CreatedAt, warnings)
            {
                Sources = links[requestId].ToArray()
            };
            usage = new(receipt.InputTokens, receipt.OutputTokens, receipt.UsageKind);
        }
        if (job.Status == "failed") error = new(job.ErrorCode!, "Не удалось выполнить запрос.");
        return new ServiceResult<RequestState>.Success(new(requestId, question.ChatId, question.Id,
            Status(job), receipt.AcceptedAt, job.UpdatedAt, receipt.ModelId, warnings, answer, usage, error));
    }
}
