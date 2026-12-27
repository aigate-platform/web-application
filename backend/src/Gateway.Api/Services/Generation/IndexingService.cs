using System.Text.Json.Serialization;
using System.Threading.Channels;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Generation;

public sealed record IndexJob(Guid JobId, string SourceKind, Guid SourceId, string Version, DateTime DeadlineAt);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IndexStatus(Guid JobId, string Version, string Status, string? ErrorCode = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReadSource(Guid SourceId, string Version, string Purpose, Guid? JobId = null,
    Guid? RequestId = null, Guid? ExecutionId = null);
public sealed record SourceSegment(string Text);
public sealed record SourceText(SourceRef Source, Scope Scope, SourceSegment[] Segments);
public interface IIndexQueue
{
    Task<PublishOutcome> PublishAsync(IndexJob job);
}

public sealed class IndexingService(IDbContextFactory<GatewayDbContext> factory, IIndexQueue queue,
    ILogger<IndexingService> logger) : BackgroundService
{
    private readonly Channel<IndexJob> pending = Channel.CreateBounded<IndexJob>(512);

    // Registration belongs to the message transaction. Only its committing caller can enqueue.
    internal static IndexJob Register(Message message, DateTime now)
    {
        message.IndexJobId = Guid.NewGuid();
        message.IndexStatus = "queued";
        message.IndexDeadlineAt = now.AddSeconds(1200);
        return new(message.IndexJobId.Value, "message", message.Id, message.Version, message.IndexDeadlineAt.Value);
    }

    internal void AfterCommit(IndexJob job)
    {
        if (!pending.Writer.TryWrite(job))
            logger.LogWarning("Q3 publisher at capacity. Registered job will expire.");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in pending.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                if (job.DeadlineAt <= DateTime.UtcNow) continue;
                if (await queue.PublishAsync(job) != PublishOutcome.Rejected) continue;
                await using var db = await factory.CreateDbContextAsync(stoppingToken);
                await db.Messages.Where(m => m.Id == job.SourceId && m.IndexJobId == job.JobId &&
                    m.IndexStatus == "queued").ExecuteUpdateAsync(set => set
                        .SetProperty(m => m.IndexStatus, "failed")
                        .SetProperty(m => m.IndexErrorCode, "QUEUE_UNAVAILABLE"), stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError("Q3 publication outcome unknown: {Type}", ex.GetType().Name);
            }
        }
    }

    internal async Task ExpireAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var now = await db.NowAsync(ct);
        await db.Messages.Where(m => (m.IndexStatus == "queued" || m.IndexStatus == "processing") &&
            m.IndexDeadlineAt <= now).ExecuteUpdateAsync(set => set.SetProperty(m => m.IndexStatus, "failed")
                .SetProperty(m => m.IndexErrorCode, "DEADLINE_EXCEEDED"), ct);
    }

    private static async Task<(Message, Chat)> VisibleAsync(GatewayDbContext db, Guid id, string version, CancellationToken ct)
    {
        var message = await db.Messages.FromSql($"SELECT * FROM backend.messages WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(ct) ?? throw new AccessDeniedException();
        var chat = await db.Chats.SingleOrDefaultAsync(c => c.Id == message.ChatId && c.DeletedAt == null &&
            (c.ProjectId == null || db.Projects.Any(p => p.Id == c.ProjectId && p.DeletedAt == null)), ct)
            ?? throw new AccessDeniedException();
        if (message.Version != version) throw new GenerationConflictException();
        return (message, chat);
    }

    public async Task SetStatusAsync(Guid id, IndexStatus input, CancellationToken ct)
    {
        if (input.JobId == Guid.Empty || input.Status is not ("processing" or "indexed" or "failed") ||
            input.ErrorCode != null && (input.Status != "failed" || input.ErrorCode.Length is 0 or > 64 ||
                input.ErrorCode.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')))
            throw new BadHttpRequestException("Invalid index status.");
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var (message, _) = await VisibleAsync(db, id, input.Version, ct);
        if (message.IndexJobId != input.JobId) throw new GenerationConflictException();
        if (message.IndexStatus is "indexed" or "failed" && input.Status == message.IndexStatus &&
            message.IndexErrorCode is not ("DEADLINE_EXCEEDED" or "QUEUE_UNAVAILABLE") &&
            message.IndexErrorCode == input.ErrorCode) return;
        if (message.IndexDeadlineAt is not DateTime end || end <= await db.NowAsync(ct) ||
            message.IndexStatus != (input.Status == "processing" ? "queued" : "processing"))
            throw new GenerationConflictException();
        message.IndexStatus = input.Status;
        message.IndexErrorCode = input.ErrorCode;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<SourceText> ReadAsync(ReadSource input, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        Chat? target = null;
        if (input is { Purpose: "retrieval", RequestId: Guid request, ExecutionId: Guid execution, JobId: null })
        {
            var (work, _) = await ExecutionService.BeforeDispatchAsync(db, request, execution, ct);
            target = await db.Chats.SingleAsync(c => c.Id == work.ChatId, ct);
        }
        else if (input is not { Purpose: "index", JobId: not null, RequestId: null, ExecutionId: null })
            throw new BadHttpRequestException("Invalid source purpose.");
        var (message, chat) = await VisibleAsync(db, input.SourceId, input.Version, ct);
        if (target is null)
        {
            if (message.IndexStatus != "processing" || message.IndexJobId != input.JobId ||
                message.IndexDeadlineAt is not DateTime end || end <= await db.NowAsync(ct))
                throw new GenerationConflictException();
        }
        else if (message.IndexStatus != "indexed" || (chat.Id != target.Id &&
            (target.ProjectId == null || target.ProjectId != chat.ProjectId))) throw new AccessDeniedException();
        await tx.CommitAsync(ct);
        return new(new("message", message.Id, message.Version, chat.Id, chat.ProjectId),
            new(chat.ProjectId.HasValue ? "project" : "personal", chat.Id, chat.ProjectId), [new(message.Text)]);
    }
}
