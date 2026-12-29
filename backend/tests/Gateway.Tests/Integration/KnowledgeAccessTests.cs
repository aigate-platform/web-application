using Gateway.Api.Controllers.Internal;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    [Fact]
    public async Task KnowledgeScopeRemainsUnboundForAnActiveExecution()
    {
        await Seed();
        var claim = await Start(chat);
        var access = new AccessService(factory);
        var source = new SourceRef("file", Guid.NewGuid(), "v1");
        var inquiry = new AccessInput("retrieve", new Scope("knowledge"), actor, Sources: [source]);
        var read = await access.CheckAsync(inquiry, default);
        Assert.True(read.Allowed && Assert.Single(read.Sources).Allowed);

        var probe = inquiry with { ActorId = null, RequestId = claim.RequestId, ExecutionId = claim.ExecutionId };
        var scoped = await access.CheckAsync(probe, default);
        Assert.True(scoped.Allowed && Assert.Single(scoped.Sources).Allowed);
        Assert.Equal(inquiry.Scope, scoped.Scope);
        Assert.True((await access.CheckAsync(probe with { Action = "dispatch" }, default)).Allowed);
        Assert.False((await access.CheckAsync(inquiry with { Action = "dispatch" }, default)).Allowed);
        foreach (var invalid in new[]
        {
            probe with { Scope = new("knowledge", chat) },
            probe with { Scope = new("knowledge", ProjectId: Guid.NewGuid()) },
            probe with { OwnerId = actor }, probe with { IncidentId = Guid.NewGuid() },
            probe with { IncludeDeleted = true }, probe with { Action = "manage_knowledge" }
        })
            Assert.False((await access.CheckAsync(invalid, default)).Allowed);
        await Assert.ThrowsAsync<AccessDeniedException>(() => access.CheckAsync(probe with { ActorId = Guid.NewGuid() }, default));
        await Assert.ThrowsAsync<GenerationConflictException>(() => access.CheckAsync(probe with { ExecutionId = Guid.NewGuid() }, default));

        var context = await Work.ContextAsync(claim.RequestId, claim.ExecutionId, default);
        var wrongKind = await access.CheckAsync(probe with { Sources = [context.Question.Source, source with { ChatId = chat }] }, default);
        Assert.All(wrongKind.Sources, decision => Assert.False(decision.Allowed));
        var mixed = await access.CheckAsync(probe with { Scope = context.Scope, Sources = [context.Question.Source, source] }, default);
        Assert.All(mixed.Sources, decision => Assert.True(decision.Allowed));
    }

    [Fact]
    public async Task KnowledgeDispatchStoresOnlyVersionedUnboundFiles()
    {
        await Seed();
        var claim = await Start(chat);
        var context = await Work.ContextAsync(claim.RequestId, claim.ExecutionId, default);
        var source = new SourceRef("file", Guid.NewGuid(), "v1");
        var read = await new AccessService(factory).CheckAsync(new("retrieve", new Scope("knowledge"), actor, Sources: [source]), default);
        Assert.True(read.Allowed && Assert.Single(read.Sources).Allowed);
        var check = ValidCheck("kb-check");
        await StoreCheck(claim, check);
        var hold = await Quota.ReserveAsync(claim.RequestId, claim.ExecutionId, model, new(3, 5), default);
        Task<Dispatch> Send(params SourceRef[] sources) => Work.DispatchAsync(claim.RequestId, claim.ExecutionId,
            new(model, hold.ReservationId!.Value, check.CheckId, check.PayloadSha256!, sources, context.SettingsVersion, 1), default);

        await using var db = pg.OpenContext();
        var attachment = Guid.NewGuid();
        db.RequestFiles.Add(new() { RequestId = claim.RequestId, FileId = attachment });
        await db.SaveChangesAsync();
        var relabelled = new AccessInput("retrieve", new Scope("knowledge"), null, claim.RequestId,
            claim.ExecutionId, Sources: [source with { SourceId = attachment }]);
        Assert.False(Assert.Single((await new AccessService(factory).CheckAsync(relabelled, default)).Sources).Allowed);
        foreach (var invalid in new[]
        {
            source with { SourceId = Guid.Empty }, source with { Version = " " },
            source with { ProjectId = Guid.NewGuid() }, source with { ChatId = other },
            source with { Kind = "message" }, source with { SourceId = attachment }
        })
            await Assert.ThrowsAsync<AccessDeniedException>(() => Send(invalid));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Send(source, source with { ChatId = chat }));

        var dispatched = await Send(source);
        Assert.NotEqual(Guid.Empty, dispatched.DispatchId);
        var stored = await db.RequestSources.SingleAsync(s => s.RequestId == claim.RequestId);
        Assert.Equal(source.SourceId, stored.SourceId);
        Assert.Equal(source.Version, stored.Version);
        Assert.Null(stored.ChatId);
        Assert.Null(stored.ProjectId);
    }

    [Fact]
    public async Task KnowledgeAccessRechecksProjectRoleAndFileRevocationsBeforeMixedDispatch()
    {
        await Seed();
        await using var db = pg.OpenContext();
        var owner = Guid.NewGuid();
        var project = Guid.NewGuid();
        db.Users.Add(Person(owner));
        db.Projects.Add(new() { Id = project, OwnerId = owner, Title = "Project" });
        var member = new ProjectMember { ProjectId = project, UserId = actor, Role = "editor" };
        db.ProjectMembers.Add(member);
        foreach (var room in await db.Chats.Where(r => r.Id == chat || r.Id == other).ToArrayAsync())
        {
            room.PersonalOwnerId = null;
            room.ProjectId = project;
        }
        await db.SaveChangesAsync();

        var claim = await Start(chat);
        var context = await Work.ContextAsync(claim.RequestId, claim.ExecutionId, default);
        var library = new SourceRef("file", Guid.NewGuid(), "v1");
        var linked = new SourceRef("file", Guid.NewGuid(), "v1", other, project);
        var access = new AccessService(factory);
        var probe = new AccessInput("retrieve", new Scope("knowledge"), null, claim.RequestId, claim.ExecutionId, Sources: [library]);
        Assert.True(Assert.Single((await access.CheckAsync(probe, default)).Sources).Allowed);
        member.Role = "viewer";
        await db.SaveChangesAsync();
        Assert.False((await access.CheckAsync(probe, default)).Allowed);
        Assert.False((await access.CheckAsync(probe with { Scope = context.Scope }, default)).Allowed);
        member.Role = "editor";
        await db.SaveChangesAsync();

        var check = ValidCheck("kb-project-check");
        await StoreCheck(claim, check);
        var hold = await Quota.ReserveAsync(claim.RequestId, claim.ExecutionId, model, new(3, 5), default);
        Task<Dispatch> Send(SourceRef file) => Work.DispatchAsync(claim.RequestId, claim.ExecutionId,
            new(model, hold.ReservationId!.Value, check.CheckId, check.PayloadSha256!,
                [context.Question.Source, linked, file], context.SettingsVersion, 1), default);
        db.FileAccessRevocations.Add(new() { FileId = library.SourceId });
        db.FileAccessRevocations.Add(new() { FileId = linked.SourceId, ChatId = chat });
        await db.SaveChangesAsync();
        Assert.False(Assert.Single((await access.CheckAsync(probe, default)).Sources).Allowed);
        await Assert.ThrowsAsync<AccessDeniedException>(() => Send(library));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Send(linked with { ChatId = null, ProjectId = null }));
        Assert.NotEqual(Guid.Empty, (await Send(library with { SourceId = Guid.NewGuid() })).DispatchId);
    }

    [Fact]
    public async Task AccessCheckRejectsConflictingExecutionHeaders()
    {
        await Seed();
        var claim = await Start(chat);
        var controller = new ExecutionController(Work, Quota, new AccessService(factory), Finish)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var probe = new AccessInput("retrieve", new Scope("knowledge"), null, claim.RequestId, claim.ExecutionId);
        Assert.IsType<OkObjectResult>(await controller.CheckAccess(probe, default));
        var headers = controller.Request.Headers;
        headers["X-Request-Id"] = claim.RequestId.ToString();
        headers["X-Execution-Id"] = Guid.NewGuid().ToString();
        await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.CheckAccess(probe, default));
        headers["X-Execution-Id"] = claim.ExecutionId.ToString();
        Assert.IsType<OkObjectResult>(await controller.CheckAccess(probe, default));
        headers["X-Request-Id"] = Guid.NewGuid().ToString();
        await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.CheckAccess(probe, default));
    }
}
