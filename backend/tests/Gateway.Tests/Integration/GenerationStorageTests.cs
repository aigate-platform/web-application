using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    private readonly PayloadCipher cipher = new(RandomNumberGenerator.GetBytes(32));

    private CheckData ValidCheck(string id) => new(id, model, "done", new string('b', 64),
        JsonSerializer.SerializeToElement(new { model = "test", messages = new[] { new { role = "user", content = "MASKED_DATA" } },
            stream = false, max_tokens = 20 }), 2, ["r1"], new() { ["email"] = 2 });

    private async Task<StoredCheck> StoreCheck(Claim claim, CheckData data, bool commit = true)
    {
        await using var db = factory.CreateDbContext();
        await using var tx = await db.Database.BeginTransactionAsync();
        var result = await new DlpCheckStore(keys, cipher).StoreAsync(db, claim.RequestId, claim.ExecutionId, data, default);
        if (commit) await tx.CommitAsync();
        return result;
    }

    [Fact]
    public async Task RepeatedChecksAggregateOnceAndTechnicalFailuresAreSeparate()
    {
        await Seed();
        var claim = await Start(chat);
        var data = ValidCheck("check-1");
        var concurrent = await Task.WhenAll(StoreCheck(claim, data), StoreCheck(claim, data));
        Assert.Single(concurrent, r => r.Inserted);
        Assert.Single(concurrent, r => r.NewIncidentId.HasValue);
        await Assert.ThrowsAsync<GenerationConflictException>(() => StoreCheck(claim, data with { ReplacementCount = 99 }));
        var second = await StoreCheck(claim, data with { CheckId = "check-2", RuleIds = ["r1", "r2"] });
        Assert.True(second.Inserted);
        Assert.Null(second.NewIncidentId);
        var failed = new CheckData("check-3", model, "failed", ErrorCode: "DLP_UNAVAILABLE");
        await StoreCheck(claim, failed);
        Assert.False((await StoreCheck(claim, failed)).Inserted);

        await using var db = factory.CreateDbContext();
        var incidents = await db.Incidents.Where(i => i.RequestId == claim.RequestId).ToArrayAsync();
        var detection = Assert.Single(incidents, i => i.Kind == "dlp_detection");
        Assert.Equal(4, detection.ReplacementCount);
        Assert.Equal(new[] { "r1", "r2" }, detection.RuleIds);
        Assert.Equal(actor, detection.ActorId);
        Assert.Equal("DLP_UNAVAILABLE", Assert.Single(incidents, i => i.Kind == "technical_error").ErrorCode);
        Assert.Equal(3, await db.DlpChecks.CountAsync(d => d.RequestId == claim.RequestId));
        Assert.Equal(2, await db.RequestPayloads.CountAsync(p => p.RequestId == claim.RequestId));
        Assert.False(await db.RequestPayloads.AnyAsync(p => p.RequestId == claim.RequestId && p.CheckId == failed.CheckId));
    }

    [Fact]
    public async Task ProtectedContextIsAuthenticatedBoundToCheckAndExpiresIndependently()
    {
        await Seed();
        var claim = await Start(chat);
        var data = ValidCheck("abc");
        await StoreCheck(claim, data);
        await using var db = factory.CreateDbContext();
        var row = await db.RequestPayloads.SingleAsync(p => p.RequestId == claim.RequestId);
        var check = await db.DlpChecks.SingleAsync(d => d.RequestId == claim.RequestId);
        Assert.DoesNotContain("MASKED_DATA", Encoding.UTF8.GetString(row.Ciphertext));
        Assert.DoesNotContain("MASKED_DATA", check.EntityCounts);
        Assert.True(JsonElement.DeepEquals(data.PreparedPayload!.Value,
            cipher.Decrypt(row, check.PayloadSha256!, check.CreatedAt)!.Value));
        Assert.Null(cipher.Decrypt(row, check.PayloadSha256!, row.ExpiresAt));
        Assert.Throws<AuthenticationTagMismatchException>(() => cipher.Decrypt(row, new string('c', 64), check.CreatedAt));
        row.Ciphertext[^1] ^= 1;
        Assert.Throws<AuthenticationTagMismatchException>(() => cipher.Decrypt(row, check.PayloadSha256!, check.CreatedAt));
        await db.RequestPayloads.Where(p => p.RequestId == claim.RequestId).ExecuteDeleteAsync();
        Assert.True(await db.DlpChecks.AnyAsync(d => d.RequestId == claim.RequestId));
        Assert.True(await db.Incidents.AnyAsync(i => i.RequestId == claim.RequestId));
        Assert.False((await StoreCheck(claim, data)).Inserted);
        Assert.False(await db.RequestPayloads.AnyAsync(p => p.RequestId == claim.RequestId));
    }

    [Fact]
    public async Task CheckCannotStoreCredentialsOrSurviveCallerRollback()
    {
        await Seed();
        var claim = await Start(chat);
        var data = ValidCheck("check");
        var unsafeBody = JsonSerializer.SerializeToElement(new { model = "test", messages = new[] {
            new { role = "user", content = "masked" } }, headers = new { Authorization = "forbidden" } });
        await Assert.ThrowsAsync<ArgumentException>(() => StoreCheck(claim, data with { PreparedPayload = unsafeBody }));
        await StoreCheck(claim, data, commit: false);
        await using var db = factory.CreateDbContext();
        Assert.False(await db.DlpChecks.AnyAsync(d => d.RequestId == claim.RequestId));
        Assert.False(await db.RequestPayloads.AnyAsync(p => p.RequestId == claim.RequestId));
        Assert.False(await db.Incidents.AnyAsync(i => i.RequestId == claim.RequestId));
    }

    [Fact]
    public async Task DatabaseRejectsSecondActiveRequestAndDuplicateSourceOrdinal()
    {
        await Seed();
        var claim = await Start(chat);
        await using var db = factory.CreateDbContext();
        var id = Guid.NewGuid();
        var now = DateTime.UtcNow;
        db.RequestAccounting.Add(new() { RequestId = id, ActorId = actor, Status = "queued", AcceptedAt = now,
            IdempotencyDigest = [1], PayloadFingerprint = [2] });
        db.Requests.Add(new() { Id = id, ChatId = chat, SelectionMode = "auto", Status = "queued", DeadlineAt = now.AddMinutes(10) });
        var conflict = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal("requests_one_active_chat", Assert.IsType<PostgresException>(conflict.InnerException).ConstraintName);
        db.ChangeTracker.Clear();
        Assert.False(await db.RequestAccounting.AnyAsync(a => a.RequestId == id));
        RequestSource Ref() => new() { RequestId = claim.RequestId, SourceKind = "message", SourceId = Guid.NewGuid(),
            Version = "v1", ChatId = chat, Ordinal = 0 };
        db.RequestSources.Add(Ref());
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        db.RequestSources.Add(Ref());
        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(duplicate.InnerException).SqlState);
    }

    [Fact]
    public async Task PurgingTerminalChatRemovesProvenanceAndProtectedDataButPreservesSingleCharge()
    {
        await Seed();
        var c = await Start(chat);
        var context = await Work.ContextAsync(c.RequestId, c.ExecutionId, default);
        var check = ValidCheck("gate");
        await StoreCheck(c, check);
        var hold = await Quota.ReserveAsync(c.RequestId, c.ExecutionId, model, new(3, 5), default);
        var source = context.Question.Source with { Locator = JsonSerializer.SerializeToElement(new { start_char = 1, end_char = 3 }) };
        var gate = new DispatchInput(model, hold.ReservationId!.Value, check.CheckId, check.PayloadSha256!,
            [source], context.SettingsVersion, 1);
        var dispatch = await Work.DispatchAsync(c.RequestId, c.ExecutionId, gate, default);
        var result = new FinalResult("completed", model, dispatch.DispatchId, "provider_responded", "answer",
            new(4, 6, "actual"), Sources: [source with { Locator = JsonSerializer.SerializeToElement(new { end_char = 3, start_char = 1 }) }]);
        var changed = source with { Locator = JsonSerializer.SerializeToElement(new { start_char = 2, end_char = 3 }) };
        await Assert.ThrowsAsync<GenerationConflictException>(() =>
            Finish.FinishAsync(c.RequestId, c.ExecutionId, result with { Sources = [changed] }, default));
        Assert.True(await Finish.FinishAsync(c.RequestId, c.ExecutionId, result, default));
        await using var db = factory.CreateDbContext();
        var stored = await db.RequestSources.SingleAsync(s => s.RequestId == c.RequestId);
        Assert.Equal(source.SourceId, stored.SourceId);
        Assert.Equal(source.Version, stored.Version);
        Assert.Equal(1, JsonSerializer.Deserialize<JsonElement>(stored.Locator!).GetProperty("start_char").GetInt32());
        var job = await db.Requests.SingleAsync(r => r.Id == c.RequestId);
        Assert.Equal(check.CheckId, job.DispatchCheckId);
        Assert.Equal("provider_responded", job.Delivery);
        await db.Chats.Where(r => r.Id == chat).ExecuteDeleteAsync();
        Assert.False(await db.Requests.AnyAsync(r => r.Id == c.RequestId));
        Assert.False(await db.RequestSources.AnyAsync(s => s.RequestId == c.RequestId));
        Assert.False(await db.Messages.AnyAsync(s => s.RequestId == c.RequestId));
        Assert.False(await db.Incidents.AnyAsync(s => s.RequestId == c.RequestId));
        Assert.False(await db.DlpChecks.AnyAsync(s => s.RequestId == c.RequestId));
        Assert.False(await db.RequestPayloads.AnyAsync(s => s.RequestId == c.RequestId));
        var receipt = await db.RequestAccounting.SingleAsync(a => a.RequestId == c.RequestId);
        Assert.Equal(10, receipt.ChargedTokens);
        Assert.Equal(actor, receipt.ActorId);
        Assert.Equal(model, receipt.ModelId);
    }
}
