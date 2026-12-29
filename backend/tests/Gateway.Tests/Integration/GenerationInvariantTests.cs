using System.Net;
using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    [Fact]
    public async Task DlpNotificationsFollowIncidentAndRecipientInSameTransaction()
    {
        await Seed();
        var claim = await Start(chat);
        await using var db = pg.OpenContext();
        User Staff(string role)
        {
            var user = Person(Guid.NewGuid());
            user.Role = role;
            return user;
        }
        var admin = Staff("administrator");
        var moderator = Staff("moderator");
        var blocked = Staff("moderator");
        blocked.BlockedAt = DateTime.UtcNow;
        db.Users.AddRange(admin, moderator, blocked);
        await db.SaveChangesAsync();

        var rolledBack = await StoreCheck(claim, ValidCheck("rollback"), commit: false);
        Assert.NotNull(rolledBack.NewIncidentId);
        Assert.False(await db.Notifications.AnyAsync(n => n.IncidentId == rolledBack.NewIncidentId));
        var checks = await Task.WhenAll(StoreCheck(claim, ValidCheck("one")),
            StoreCheck(claim, ValidCheck("two")), StoreCheck(claim, ValidCheck("one")));
        var incident = Assert.Single(checks, c => c.NewIncidentId.HasValue).NewIncidentId;
        var failure = new CheckData("error", model, "failed", ErrorCode: "DLP_UNAVAILABLE");
        var failed = await StoreCheck(claim, failure);
        await StoreCheck(claim, failure);
        var recipients = new[] { admin.Id, moderator.Id, blocked.Id, actor };
        var rows = await db.Notifications.AsNoTracking().Where(n => recipients.Contains(n.RecipientId) &&
            (n.IncidentId == incident || n.IncidentId == failed.NewIncidentId)).ToArrayAsync();
        Assert.Equal(4, rows.Length);
        foreach (var id in new[] { admin.Id, moderator.Id })
        {
            Assert.Single(rows, n => n.RecipientId == id && n.IncidentId == incident && n.Kind == "dlp_masking");
            Assert.Single(rows, n => n.RecipientId == id && n.IncidentId == failed.NewIncidentId && n.Kind == "dlp_error");
        }
        var own = rows.First(n => n.RecipientId == moderator.Id);
        Assert.False(await db.MarkNotificationReadAsync(admin.Id, own.Id, default));
        Assert.True(await db.MarkNotificationReadAsync(moderator.Id, own.Id, default));
        var first = await db.Notifications.Where(n => n.Id == own.Id).Select(n => n.ReadAt).SingleAsync();
        Assert.NotNull(first);
        Assert.True(await db.MarkNotificationReadAsync(moderator.Id, own.Id, default));
        Assert.Equal(first, (await db.Notifications.SingleAsync(n => n.Id == own.Id)).ReadAt);
        Assert.Equal(4, (await db.Incidents.SingleAsync(i => i.Id == incident)).ReplacementCount);
    }

    [Fact]
    public async Task QuotaWarningsRequireAValidUniqueBucketAndThreshold()
    {
        await Seed();
        var c = await Start(chat);
        await Quota.ReserveAsync(c.RequestId, c.ExecutionId, model, new(3, 5), default);
        await using var db = pg.OpenContext();
        var bucket = await db.QuotaBuckets.SingleAsync(b => b.UserId == actor && b.Period == "week");
        async Task Add(int threshold, string kind)
        {
            await using var insert = pg.OpenContext();
            insert.Notifications.Add(new Notification { RecipientId = actor, Kind = kind,
                QuotaBucketId = bucket.Id, ThresholdPercent = threshold });
            await insert.SaveChangesAsync();
        }
        await Add(10, "quota_warning");
        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => Add(10, "quota_warning"));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)duplicate.InnerException!).SqlState);
        await Assert.ThrowsAsync<DbUpdateException>(() => Add(101, "quota_warning"));
        await Assert.ThrowsAsync<DbUpdateException>(() => Add(20, "dlp_masking"));
    }

    [Theory]
    [InlineData("price")]
    [InlineData("key")]
    [InlineData("prompt")]
    public async Task ConfigChangeAfterContextRejectsDispatch(string field)
    {
        await Seed();
        var c = await Start(chat);
        var context = await Work.ContextAsync(c.RequestId, c.ExecutionId, default);
        var check = ValidCheck("version");
        await StoreCheck(c, check);
        var hold = await Quota.ReserveAsync(c.RequestId, c.ExecutionId, model, new(1, 2), default);
        await using var db = pg.OpenContext();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await db.LockAccessAsync(default);
            var row = await db.Models.SingleAsync(m => m.Id == model);
            row.AvailabilityCheckedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            Assert.Equal(1, row.ConfigVersion);
            switch (field)
            {
                case "price": row.PriceRubPerToken = 0.001m; break;
                case "key":
                    row.ApiKeyCiphertext = [1, 2, 3];
                    row.ApiKeyKeyVersion = "synthetic";
                    break;
                case "prompt": (await db.GatewaySettings.SingleAsync()).SystemPrompt += " update"; break;
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        var gate = new DispatchInput(model, hold.ReservationId!.Value, check.CheckId, check.PayloadSha256!,
            [], context.SettingsVersion, context.Models.Single().ModelConfigVersion);
        await Assert.ThrowsAsync<ConfigurationChangedException>(() =>
            Work.DispatchAsync(c.RequestId, c.ExecutionId, gate, default));
        Assert.Null((await db.Requests.SingleAsync(r => r.Id == c.RequestId)).DispatchId);
        await Finish.FinishAsync(c.RequestId, c.ExecutionId, new("failed", ErrorCode: "CONFIG_CHANGED"), default);
        Assert.Equal("released", (await db.QuotaReservations.SingleAsync(r => r.RequestId == c.RequestId)).State);
    }

    [Fact]
    public async Task HiddenChatAfterDispatchStaysHiddenButAnswerIsCharged()
    {
        await Seed();
        var c = await Start(chat);
        var context = await Work.ContextAsync(c.RequestId, c.ExecutionId, default);
        var check = ValidCheck("hidden");
        await StoreCheck(c, check);
        var hold = await Quota.ReserveAsync(c.RequestId, c.ExecutionId, model, new(1, 2), default);
        var dispatch = await Work.DispatchAsync(c.RequestId, c.ExecutionId,
            new(model, hold.ReservationId!.Value, check.CheckId, check.PayloadSha256!, [], context.SettingsVersion, 1), default);
        await using var db = pg.OpenContext();
        var room = await db.Chats.SingleAsync(r => r.Id == chat);
        room.DeletedAt = DateTime.UtcNow;
        room.PurgeAfter = room.DeletedAt.Value.AddDays(1);
        room.DeletedBy = actor;
        await db.SaveChangesAsync();
        await db.Entry(room).ReloadAsync(); // Compare PostgreSQL timestamps on both sides of finalization.
        var purge = room.PurgeAfter;
        await Finish.FinishAsync(c.RequestId, c.ExecutionId, new("completed", model, dispatch.DispatchId,
            "provider_responded", "hidden answer", new(1, 2, "actual")), default);
        await db.Entry(room).ReloadAsync();
        Assert.NotNull(room.DeletedAt);
        Assert.Equal(purge, room.PurgeAfter);
        Assert.Equal(3, (await db.RequestAccounting.SingleAsync(a => a.RequestId == c.RequestId)).ChargedTokens);
        Assert.Equal(1, await db.Messages.CountAsync(m => m.ChatId == chat && m.Role == "assistant"));
        Assert.IsType<ServiceResult<RequestState>.Failure>(await Api.GetAsync(await LifecycleActorAsync(actor), c.RequestId, default));
    }

    [Fact]
    public async Task RevokedEditorCannotPollEvenWhenTheJobAlreadyDispatched()
    {
        await Seed();
        await using var db = pg.OpenContext();
        var owner = Person(Guid.NewGuid());
        var project = Guid.NewGuid();
        var member = new ProjectMember { ProjectId = project, UserId = actor, Role = "editor" };
        db.Users.Add(owner);
        db.Projects.Add(new() { Id = project, OwnerId = owner.Id, Title = "Shared" });
        db.ProjectMembers.Add(member);
        var room = await db.Chats.SingleAsync(r => r.Id == chat);
        room.PersonalOwnerId = null;
        room.ProjectId = project;
        await db.SaveChangesAsync();
        var c = await Start(chat);
        var ctx = await Work.ContextAsync(c.RequestId, c.ExecutionId, default);
        var check = ValidCheck("shared");
        await StoreCheck(c, check);
        var hold = await Quota.ReserveAsync(c.RequestId, c.ExecutionId, model, new(1, 2), default);
        var dispatch = await Work.DispatchAsync(c.RequestId, c.ExecutionId,
            new(model, hold.ReservationId!.Value, check.CheckId, check.PayloadSha256!, [], ctx.SettingsVersion, 1), default);
        await using var app = await CatalogApp();
        using var ownerClient = await InboxClient(app, owner.Id);
        using var removedClient = await InboxClient(app, actor);
        var target = $"projects/{project}/members/{actor}";
        Assert.Equal(HttpStatusCode.NoContent, (await ownerClient.DeleteAsync(target)).StatusCode);
        await CatalogResponse(await removedClient.GetAsync($"requests/{c.RequestId}"), HttpStatusCode.NotFound);
        await Finish.FinishAsync(c.RequestId, c.ExecutionId, new("completed", model, dispatch.DispatchId,
            "provider_responded", "shared answer", new(1, 2, "actual")), default);
        Assert.IsType<ServiceResult<RequestState>.Failure>(await Api.GetAsync(await LifecycleActorAsync(actor), c.RequestId, default));
        var state = Assert.IsType<ServiceResult<RequestState>.Success>(await Api.GetAsync(await LifecycleActorAsync(owner.Id), c.RequestId, default));
        Assert.Equal("shared answer", state.Value.Answer!.Text);
        await CatalogResponse(await removedClient.GetAsync($"requests/{c.RequestId}"), HttpStatusCode.NotFound);
        await CatalogResponse(await ownerClient.GetAsync($"requests/{c.RequestId}"));
        var charge = await db.RequestAccounting.SingleAsync(a => a.RequestId == c.RequestId);
        Assert.Equal(actor, charge.ActorId);
        Assert.Equal(3, charge.ChargedTokens);
    }

    [Fact]
    public async Task WatchdogContinuesPastInconsistentRequestAndRetriesItNextPass()
    {
        await Seed();
        var first = await Start(chat);
        var next = await Start(other);
        await using var db = pg.OpenContext();
        var past = DateTime.UtcNow.AddSeconds(-5);
        var row = db.RequestAccounting.Where(a => a.RequestId == first.RequestId);
        await row.ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, "queued"));
        await db.Requests.Where(r => r.Id == first.RequestId).ExecuteUpdateAsync(s => s.SetProperty(r => r.DeadlineAt, past));
        await db.Requests.Where(r => r.Id == next.RequestId).ExecuteUpdateAsync(s => s.SetProperty(r => r.DeadlineAt, past.AddSeconds(1)));
        try
        {
            Assert.Equal(1, await Finish.SweepAsync(default));
            Assert.Equal("DEADLINE_EXCEEDED", (await db.Requests.AsNoTracking().SingleAsync(r => r.Id == next.RequestId)).ErrorCode);
        }
        finally
        {
            await row.ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, "processing"));
        }
        Assert.Equal(1, await Finish.SweepAsync(default));
        Assert.Equal(0, await Finish.SweepAsync(default));
    }

    [Fact]
    public async Task DeadlineWinsAgainstConcurrentLateSuccessAndReleasesChatOnce()
    {
        await Seed();
        var c = await Start(chat);
        var ctx = await Work.ContextAsync(c.RequestId, c.ExecutionId, default);
        var hold = await Quota.ReserveAsync(c.RequestId, c.ExecutionId, model, new(3, 5), default);
        var check = ValidCheck("deadline");
        await StoreCheck(c, check);
        var dispatch = await Work.DispatchAsync(c.RequestId, c.ExecutionId,
            new(model, hold.ReservationId!.Value, check.CheckId, check.PayloadSha256!, [], ctx.SettingsVersion, 1), default);
        await using var db = pg.OpenContext();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.LockAccessAsync(default);
        await db.Requests.Where(r => r.Id == c.RequestId).ExecuteUpdateAsync(s =>
            s.SetProperty(r => r.DeadlineAt, DateTime.UtcNow.AddSeconds(-1)));
        var late = new FinalResult("completed", model, dispatch.DispatchId, "provider_responded", "late", new(3, 5, "actual"));
        var result = Finish.FinishAsync(c.RequestId, c.ExecutionId, late, default);
        var expiry = Finish.ExpireAsync(c.RequestId, default);
        await tx.CommitAsync();
        await Assert.ThrowsAsync<GenerationConflictException>(() => result);
        Assert.True(await expiry);
        Assert.False(await Finish.ExpireAsync(c.RequestId, default));
        Assert.Single(await db.Messages.Where(m => m.RequestId == c.RequestId).ToArrayAsync());
        Assert.Equal(0, (await db.RequestAccounting.SingleAsync(a => a.RequestId == c.RequestId)).ChargedTokens);
        Assert.Equal("released", (await db.QuotaReservations.SingleAsync(r => r.Id == hold.ReservationId)).State);
        Assert.IsType<ServiceResult<AcceptedMessage>.Success>(await Api.AcceptAsync(actor, chat, "next", Text, default));
    }

    [Fact]
    public async Task AutoIncidentTracksDispatchedModelWhenReplacementReservationIsDenied()
    {
        await Seed();
        await using var db = pg.OpenContext();
        var alternative = await db.Models.AsNoTracking().SingleAsync(m => m.Id == model);
        alternative.Id = Guid.NewGuid();
        alternative.ProviderModelId = "alternative";
        db.Models.Add(alternative);
        db.QuotaLimits.Add(new QuotaLimit { UserId = actor, ModelId = alternative.Id, HourLimit = 5, DayLimit = 10, WeekLimit = 20 });
        await db.SaveChangesAsync();

        var accepted = Assert.IsType<ServiceResult<AcceptedMessage>.Success>(await Api.AcceptAsync(actor, chat,
            "auto-fallback", Text with { Model = new("auto") }, default)).Value;
        var id = accepted.RequestId;
        var claim = await Work.ClaimAsync(id, "worker", default);
        var context = await Work.ContextAsync(id, claim.ExecutionId, default);
        var first = ValidCheck("initial");
        await StoreCheck(claim, first);
        var hold = await Quota.ReserveAsync(id, claim.ExecutionId, model, new(3, 5), default);
        var second = ValidCheck("alternative") with
        {
            ModelId = alternative.Id, RuleIds = ["r2"], PayloadSha256 = new string('c', 64),
            PreparedPayload = System.Text.Json.JsonSerializer.SerializeToElement(new
            {
                model = alternative.ProviderModelId, messages = new[] { new { role = "user", content = "MASKED_DATA" } },
                stream = false, max_tokens = 20
            })
        };
        await StoreCheck(claim, second);
        Assert.False((await Quota.ReserveAsync(id, claim.ExecutionId, alternative.Id, new(3, 5), default)).Eligible);

        await Work.DispatchAsync(id, claim.ExecutionId, new(model, hold.ReservationId!.Value,
            first.CheckId, first.PayloadSha256!, [], context.SettingsVersion, 1), default);
        var incident = await db.Incidents.SingleAsync(i => i.RequestId == id);
        Assert.Equal(model, incident.ModelId);
        Assert.Equal(4, incident.ReplacementCount);
        Assert.Equal(new[] { "r1", "r2" }, incident.RuleIds);
        Assert.Equal(alternative.Id, (await db.DlpChecks.SingleAsync(d =>
            d.RequestId == id && d.CheckId == second.CheckId)).ModelId);
    }

    [Fact]
    public async Task AutoReplacementAndChargeStayInOriginalUtcPeriods()
    {
        await Seed();
        await using var db = pg.OpenContext();
        var second = await db.Models.AsNoTracking().SingleAsync(m => m.Id == model);
        second.Id = Guid.NewGuid();
        second.ProviderModelId = "second";
        db.Models.Add(second);
        db.QuotaLimits.Add(new QuotaLimit { UserId = actor, ModelId = second.Id, HourLimit = 10, DayLimit = 12, WeekLimit = 15 });
        await db.SaveChangesAsync();
        var accepted = Assert.IsType<ServiceResult<AcceptedMessage>.Success>(await Api.AcceptAsync(actor, chat,
            "auto", Text with { Model = new("auto") }, default)).Value;
        var id = accepted.RequestId;
        var sunday = new DateTime(2026, 12, 13, 23, 59, 59, DateTimeKind.Utc);
        await db.RequestAccounting.Where(a => a.RequestId == id).ExecuteUpdateAsync(s => s.SetProperty(a => a.AcceptedAt, sunday));
        var c = await Work.ClaimAsync(id, "worker", default);
        var ctx = await Work.ContextAsync(id, c.ExecutionId, default);
        var original = await Quota.ReserveAsync(id, c.ExecutionId, model, new(2, 3), default);
        Assert.False((await Quota.ReserveAsync(id, c.ExecutionId, second.Id, new(10, 1), default)).Eligible);
        Assert.Equal(original.ReservationId, (await Quota.ReserveAsync(id, c.ExecutionId, model, new(2, 3), default)).ReservationId);
        var changed = await Quota.ReserveAsync(id, c.ExecutionId, second.Id, new(3, 5), default);
        var check = ValidCheck("second") with { ModelId = second.Id };
        await StoreCheck(c, check);
        var dispatch = await Work.DispatchAsync(id, c.ExecutionId, new(second.Id, changed.ReservationId!.Value,
            check.CheckId, check.PayloadSha256!, [], ctx.SettingsVersion, second.ConfigVersion), default);
        await Finish.FinishAsync(id, c.ExecutionId, new("completed", second.Id, dispatch.DispatchId,
            "provider_responded", "answer", new(3, 4, "actual")), default);
        var buckets = await db.QuotaBuckets.Where(b => b.UserId == actor).ToArrayAsync();
        Assert.Equal(6, buckets.Length);
        Assert.All(buckets, b =>
        {
            Assert.Equal(sunday.AddSeconds(1), b.EndsAt);
            Assert.Equal(0, b.ReservedTokens);
            Assert.Equal(b.ModelId == model ? 0 : 7, b.UsedTokens);
        });
    }
}
