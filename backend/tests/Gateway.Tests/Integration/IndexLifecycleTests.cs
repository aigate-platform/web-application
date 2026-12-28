using System.Text.Json;
using System.Text.Json.Nodes;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Gateway.Api.Services.Generation;
using Gateway.Api.Workers;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    private async Task<CurrentUser> LifecycleActorAsync(Guid userId)
    {
        await using var db = pg.OpenContext();
        var tokens = new SessionTokens(new byte[32], TimeProvider.System);
        var session = tokens.Create(userId, out _);
        db.Sessions.Add(session);
        await db.SaveChangesAsync();
        return new(userId, session.Id, "user", false, false);
    }

    private sealed class IndexPublisher(Factory factory) : IIndexQueue
    {
        public readonly TaskCompletionSource<IndexJob> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls;
        public async Task<PublishOutcome> PublishAsync(IndexJob job)
        {
            Interlocked.Increment(ref Calls);
            await using var db = factory.CreateDbContext();
            if (await db.Messages.AnyAsync(m => m.Id == job.SourceId && m.IndexJobId == job.JobId && m.IndexStatus == "queued"))
                Result.TrySetResult(job);
            return PublishOutcome.Unknown;
        }
    }

    [Fact]
    public async Task IndexAfterCommitDoesNotReplayAndRejectsLateOrCrossChatReads()
    {
        await Seed();
        var publisher = new IndexPublisher(factory);
        using var indexing = new IndexingService(factory, publisher, NullLogger<IndexingService>.Instance);
        await indexing.StartAsync(default);
        var api = new GenerationService(factory, keys, queue, Finish, binding, indexing);
        for (var i = 0; i < 2; i++)
            Assert.IsType<ServiceResult<AcceptedMessage>.Success>(await api.AcceptAsync(actor, chat, "first", Text, default));
        var job = await publisher.Result.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var claim = new IndexStatus(job.JobId, job.Version, "processing");
        var read = new ReadSource(job.SourceId, job.Version, "index", job.JobId);
        Task Update(IndexStatus status) => indexing.SetStatusAsync(job.SourceId, status, default);
        await Assert.ThrowsAsync<GenerationConflictException>(() => Update(claim with { Version = "old" }));
        await Assert.ThrowsAsync<GenerationConflictException>(() => Update(claim with { JobId = Guid.NewGuid() }));
        await Assert.ThrowsAsync<GenerationConflictException>(() => indexing.ReadAsync(read, default));
        await Update(claim);
        await Assert.ThrowsAsync<GenerationConflictException>(() => Update(claim));
        Assert.Equal(Text.Text, Assert.Single((await indexing.ReadAsync(read, default)).Segments).Text);
        var done = claim with { Status = "indexed" };
        await Update(done);
        await Update(done);
        var request = await Start(other);
        await Assert.ThrowsAsync<AccessDeniedException>(() => indexing.ReadAsync(new(job.SourceId, job.Version,
            "retrieval", null, request.RequestId, request.ExecutionId), default));
        await new LifecycleService(factory, TimeProvider.System).HideAsync(await LifecycleActorAsync(actor), chat, false, default);
        await Assert.ThrowsAsync<AccessDeniedException>(() => Update(done));
        await Assert.ThrowsAsync<AccessDeniedException>(() => indexing.ReadAsync(read, default));
        await indexing.StopAsync(default);
        Assert.Equal(1, publisher.Calls);
    }

    [Fact]
    public async Task IndexTimeoutIsTerminalAndPreservesSavedText()
    {
        await Seed();
        var work = await Start(chat);
        await using var db = pg.OpenContext();
        var message = await db.Messages.SingleAsync(m => m.RequestId == work.RequestId);
        var job = IndexingService.Register(message, DateTime.UtcNow.AddHours(-1));
        await db.SaveChangesAsync();
        using var indexing = new IndexingService(factory, new IndexPublisher(factory), NullLogger<IndexingService>.Instance);
        await indexing.ExpireAsync(default);
        await Assert.ThrowsAsync<GenerationConflictException>(() => indexing.SetStatusAsync(message.Id,
            new(job.JobId, job.Version, "processing"), default));
        await db.Entry(message).ReloadAsync();
        Assert.Equal("failed", message.IndexStatus);
        Assert.Equal("DEADLINE_EXCEEDED", message.IndexErrorCode);
        Assert.Equal(Text.Text, message.Text);
    }

    private sealed class Participants(Guid? shared = null, bool fail = false) : ILifecycleClient
    {
        public readonly List<LifecycleCommand> Calls = [];
        public Task<LifecycleReceipt?> SendAsync(LifecycleParticipant service, LifecycleCommand command, CancellationToken ct)
        {
            Calls.Add(command);
            return Task.FromResult<LifecycleReceipt?>(new(command.OperationId, !fail || service != LifecycleParticipant.Ml,
                shared.HasValue ? [shared.Value] : []));
        }
    }

    private async Task MakeDue(Guid id)
    {
        await using var db = pg.OpenContext();
        var now = DateTime.UtcNow.AddMinutes(-1);
        await db.Chats.Where(c => c.Id == id || c.ProjectId == id)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.DeletedAt, now).SetProperty(c => c.PurgeAfter, now));
        var hide = await db.LifecycleOperations.SingleAsync(o => o.TargetId == id && o.Action == "hide");
        var scope = JsonNode.Parse(hide.TargetScope)!;
        scope["deleted_at"] = now;
        scope["purge_after"] = now;
        hide.TargetScope = scope.ToJsonString();
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task PurgeWaitsForTerminalAndKeepsSharedLinkAndAccounting()
    {
        await Seed();
        await using var db = pg.OpenContext();
        var project = Guid.NewGuid();
        db.Projects.Add(new Project { Id = project, OwnerId = actor, Title = "Shared" });
        await db.SaveChangesAsync();
        await db.Chats.Where(c => c.Id == chat || c.Id == other).ExecuteUpdateAsync(set =>
            set.SetProperty(c => c.PersonalOwnerId, (Guid?)null).SetProperty(c => c.ProjectId, project));
        var first = await Start(chat);
        var second = await Start(other);
        var shared = Guid.NewGuid();
        foreach (var request in new[] { first, second })
            db.RequestFiles.Add(new RequestFile { RequestId = request.RequestId, FileId = shared });
        await db.SaveChangesAsync();
        var service = new LifecycleService(factory, TimeProvider.System);
        var clients = new Participants(shared);
        await service.HideAsync(await LifecycleActorAsync(actor), chat, false, default);
        await Assert.ThrowsAsync<AccessDeniedException>(() => Work.ContextAsync(first.RequestId, first.ExecutionId, default));
        await LifecycleWorker.ProcessAsync(factory, clients, default);
        await service.ScheduleAsync(default);
        Assert.False(await db.LifecycleOperations.AnyAsync(o => o.TargetId == chat && o.Action == "purge"));
        await MakeDue(chat);
        await service.ScheduleAsync(default);
        Assert.False(await db.LifecycleOperations.AnyAsync(o => o.TargetId == chat && o.Action == "purge"));
        await Finish.FinishAsync(first.RequestId, first.ExecutionId, new("failed", ErrorCode: "ERROR"), default);
        await Task.WhenAll(service.ScheduleAsync(default), service.ScheduleAsync(default));
        await LifecycleWorker.ProcessAsync(factory, clients, default);
        Assert.Equal("completed", (await db.LifecycleOperations.SingleAsync(o => o.TargetId == chat && o.Action == "purge")).State);
        Assert.False(await db.Chats.AnyAsync(c => c.Id == chat));
        Assert.False(await db.Messages.AnyAsync(m => m.ChatId == chat));
        Assert.True(await db.RequestAccounting.AnyAsync(r => r.RequestId == first.RequestId));
        Assert.Equal(second.RequestId, (await db.RequestFiles.SingleAsync(f => f.FileId == shared)).RequestId);
        // The worker drains the shared fixture queue, including other tests' projects.
        var calls = clients.Calls.Where(c => c.TargetId == chat || c.ProjectId == project).ToArray();
        Assert.Equal(["hide", "hide", "purge", "purge"], calls.Select(c => c.Action));
        Assert.All(calls, c =>
        {
            Assert.Equal("chat", c.TargetKind);
            Assert.Equal(chat, c.TargetId);
            Assert.Equal(project, c.ProjectId);
        });
        await service.HideAsync(await LifecycleActorAsync(actor), project, true, default);
        await LifecycleWorker.ProcessAsync(factory, clients, default);
        await Finish.FinishAsync(second.RequestId, second.ExecutionId, new("failed", ErrorCode: "ERROR"), default);
        await MakeDue(project);
        await service.ScheduleAsync(default);
        await LifecycleWorker.ProcessAsync(factory, clients, default);
        Assert.False(await db.Projects.AnyAsync(p => p.Id == project));
        Assert.False(await db.RequestFiles.AnyAsync(r => r.FileId == shared));
        Assert.True(await db.RequestAccounting.AnyAsync(r => r.RequestId == second.RequestId));
    }

    [Fact]
    public async Task MissingSharedFileConfirmationBlocksDeletion()
    {
        await Seed();
        var first = await Start(chat);
        var second = await Start(other);
        var shared = Guid.NewGuid();
        await using var db = pg.OpenContext();
        foreach (var request in new[] { first, second })
            db.RequestFiles.Add(new RequestFile { RequestId = request.RequestId, FileId = shared });
        await db.SaveChangesAsync();
        var clients = new Participants();
        await new LifecycleService(factory, TimeProvider.System).HideAsync(await LifecycleActorAsync(actor), chat, false, default);
        await LifecycleWorker.ProcessAsync(factory, clients, default);
        var hide = await db.LifecycleOperations.SingleAsync(o => o.TargetId == chat);
        Assert.Equal("FILE_FAILED", hide.ErrorCode);
        Assert.Single(clients.Calls, c => c.OperationId == hide.Id && c.TargetId == chat);
        Assert.True(await db.Chats.AnyAsync(c => c.Id == chat && c.DeletedAt != null));
        Assert.Equal(2, await db.RequestFiles.CountAsync(f => f.FileId == shared));
    }

    [Fact]
    public async Task EditorMayHideRoomButNotProjectAndFailedMlCannotPurge()
    {
        await Seed();
        var project = Guid.NewGuid();
        var editor = Guid.NewGuid();
        await using var db = pg.OpenContext();
        db.Users.Add(Person(editor));
        db.Projects.Add(new Project { Id = project, OwnerId = actor, Title = "P" });
        db.ProjectMembers.Add(new ProjectMember { ProjectId = project, UserId = editor, Role = "editor" });
        await db.SaveChangesAsync();
        await db.Chats.Where(c => c.Id == chat || c.Id == other).ExecuteUpdateAsync(set =>
            set.SetProperty(c => c.PersonalOwnerId, (Guid?)null).SetProperty(c => c.ProjectId, project));
        var service = new LifecycleService(factory, TimeProvider.System);
        var editorSession = await LifecycleActorAsync(editor);
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.HideAsync(editorSession, project, true, default));
        var deleted = await service.HideAsync(editorSession, chat, false, default);
        await service.HideAsync(await LifecycleActorAsync(actor), project, true, default);
        Assert.Equal(deleted.PurgeAfter, (await db.Chats.SingleAsync(c => c.Id == chat)).PurgeAfter);
        Assert.True(await db.Chats.AnyAsync(c => c.Id == other && c.DeletedAt != null));
        await LifecycleWorker.ProcessAsync(factory, new Participants(), default);
        await MakeDue(project);
        await service.ScheduleAsync(default);
        var clients = new Participants(fail: true);
        await LifecycleWorker.ProcessAsync(factory, clients, default);
        await service.ScheduleAsync(default);
        await LifecycleWorker.ProcessAsync(factory, clients, default);
        Assert.Equal(2, clients.Calls.Count(c => c.TargetId == project && c.Action == "purge"));
        Assert.Equal("failed", (await db.LifecycleOperations.SingleAsync(o => o.TargetId == project && o.Action == "purge")).State);
        Assert.True(await db.Projects.AnyAsync(p => p.Id == project && p.DeletedAt != null));
    }
}
