using System.Text.Json;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class LifecycleTests(PostgresFixture pg) : IClassFixture<PostgresFixture>
{
    private sealed class Factory(PostgresFixture fixture) : IDbContextFactory<GatewayDbContext>
    {
        public GatewayDbContext CreateDbContext() => fixture.OpenContext();
    }

    private readonly Factory factory = new(pg);

    private async Task<Guid> Enqueue(bool file = true, bool ml = true, string action = "hide")
    {
        await using var db = factory.CreateDbContext();
        var operation = db.EnqueueLifecycle(action, "chat", Guid.NewGuid(), DateTime.UtcNow.AddMinutes(2),
            file, ml, """{"chat_id":"scope"}""");
        await db.SaveChangesAsync();
        return operation.Id;
    }

    private async Task<LifecycleOperation> Read(Guid id)
    {
        await using var db = factory.CreateDbContext();
        return await db.LifecycleOperations.SingleAsync(o => o.Id == id);
    }

    private Task<bool> Ack(Guid id, LifecycleParticipant service, bool success = true) =>
        factory.AcknowledgeLifecycleAsync(id, service, id, success, default);

    [Fact]
    public async Task SingleStartAndBothConfirmationsRequired()
    {
        var id = await Enqueue(action: "purge");
        Assert.False(await Ack(id, LifecycleParticipant.File));
        var claims = await Task.WhenAll(factory.StartLifecycleAsync(id, default), factory.StartLifecycleAsync(id, default));
        Assert.Single(claims, started => started);
        Assert.False(await factory.AcknowledgeLifecycleAsync(id, LifecycleParticipant.File, Guid.NewGuid(), true, default));
        Assert.True(await Ack(id, LifecycleParticipant.Ml));
        Assert.False(await Ack(id, LifecycleParticipant.Ml));
        var interim = await Read(id);
        Assert.Equal("processing", interim.State);
        Assert.Equal("pending", interim.FileState);
        Assert.Null(interim.FinishedAt);
        Assert.True(await Ack(id, LifecycleParticipant.File));
        var result = await Read(id);
        Assert.Equal("completed", result.State);
        Assert.NotNull(result.FinishedAt);
        Assert.Equal("scope", JsonSerializer.Deserialize<JsonElement>(result.TargetScope).GetProperty("chat_id").GetString());
        Assert.False(await Ack(id, LifecycleParticipant.File, false));
        Assert.Equal(result.FinishedAt, (await Read(id)).FinishedAt);
    }

    [Fact]
    public async Task ConcurrentServiceRepliesDoNotOverwriteOneAnother()
    {
        var id = await Enqueue();
        await factory.StartLifecycleAsync(id, default);
        var results = await Task.WhenAll(Ack(id, LifecycleParticipant.File), Ack(id, LifecycleParticipant.Ml));
        Assert.All(results, r => Assert.True(r));
        var result = await Read(id);
        Assert.Equal("completed", result.State);
        Assert.Equal("completed", result.FileState);
        Assert.Equal("completed", result.MlState);
    }

    [Fact]
    public async Task UnneededParticipantIsSkippedAndFailureCannotRestart()
    {
        var id = await Enqueue(ml: false);
        await factory.StartLifecycleAsync(id, default);
        Assert.False(await Ack(id, LifecycleParticipant.Ml));
        Assert.True(await Ack(id, LifecycleParticipant.File, false));
        var failed = await Read(id);
        Assert.Equal("failed", failed.State);
        Assert.Equal("FILE_FAILED", failed.ErrorCode);
        Assert.Equal("not_needed", failed.MlState);
        Assert.NotNull(failed.FinishedAt);
        Assert.False(await factory.StartLifecycleAsync(id, default));
        Assert.False(await Ack(id, LifecycleParticipant.File));
        var noExternalCalls = await Enqueue(false, false);
        Assert.True(await factory.StartLifecycleAsync(noExternalCalls, default));
        Assert.Equal("completed", (await Read(noExternalCalls)).State);
    }

    [Fact]
    public async Task LateResponseAndSweepCannotResurrectExpiredOperation()
    {
        var pending = await Enqueue();
        var active = await Enqueue();
        await factory.StartLifecycleAsync(active, default);
        await using var db = factory.CreateDbContext();
        await db.LifecycleOperations.Where(o => o.Id == active || o.Id == pending)
            .ExecuteUpdateAsync(set => set.SetProperty(o => o.DeadlineAt, DateTime.UtcNow.AddMinutes(-1)));
        Assert.False(await Ack(active, LifecycleParticipant.File));
        Assert.Equal(1, await factory.ExpireLifecycleAsync(default));
        Assert.Equal(0, await factory.ExpireLifecycleAsync(default));
        foreach (var id in new[] { pending, active })
        {
            var row = await Read(id);
            Assert.Equal("failed", row.State);
            Assert.Equal("DEADLINE_EXCEEDED", row.ErrorCode);
            Assert.NotNull(row.FinishedAt);
            Assert.False(await factory.StartLifecycleAsync(id, default));
        }
    }

    [Fact]
    public async Task DatabaseRejectsUnknownExternalState()
    {
        await using var db = factory.CreateDbContext();
        var row = db.EnqueueLifecycle("hide", "file", Guid.NewGuid(), DateTime.UtcNow.AddMinutes(1), true, false);
        row.FileState = "unknown";
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
    }
}
