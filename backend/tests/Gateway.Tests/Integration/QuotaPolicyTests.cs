using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    private async Task<Guid> QuotaAdmin()
    {
        await using var db = pg.OpenContext();
        var admin = Person(Guid.NewGuid());
        admin.Role = "administrator";
        db.Users.Add(admin);
        await db.SaveChangesAsync();
        return admin.Id;
    }

    private async Task<CurrentUser> QuotaAdminSessionAsync()
    {
        var session = await LifecycleActorAsync(await QuotaAdmin());
        return session with { Role = "administrator" };
    }

    private async Task<(Claim Claim, FinalResult Result)> PrepareCharge(Guid room, long charge)
    {
        var accepted = Assert.IsType<ServiceResult<AcceptedMessage>.Success>(
            await Api.AcceptAsync(actor, room, Guid.NewGuid().ToString(), Text, default)).Value;
        var c = await Work.ClaimAsync(accepted.RequestId, "worker", default);
        var context = await Work.ContextAsync(c.RequestId, c.ExecutionId, default);
        var hold = await Quota.ReserveAsync(c.RequestId, c.ExecutionId, model, new(3, 5), default);
        var check = ValidCheck("check") with { ReplacementCount = 0, RuleIds = [], EntityCounts = [] };
        await StoreCheck(c, check);
        var dispatch = await Work.DispatchAsync(c.RequestId, c.ExecutionId,
            new(model, hold.ReservationId!.Value, check.CheckId, check.PayloadSha256!, [],
                context.SettingsVersion, context.Models.Single().ModelConfigVersion), default);
        return (c, new FinalResult("completed", model, dispatch.DispatchId, "provider_responded",
            "answer", new(charge, 0, "actual")));
    }

    [Fact]
    public async Task QuotaResetKeepsReservationsReceiptsAndHistoricalBuckets()
    {
        await Seed();
        var admin = await QuotaAdminSessionAsync();
        var (first, result) = await PrepareCharge(chat, 40);
        await Finish.FinishAsync(first.RequestId, first.ExecutionId, result, default);
        var (second, next) = await PrepareCharge(other, 11);
        await using var db = pg.OpenContext();
        var past = DateTime.UtcNow.Date.AddDays(-10);
        var historical = new QuotaBucket { UserId = actor, ModelId = model, Period = "day",
            StartsAt = past, EndsAt = past.AddDays(1), UsedTokens = 55 };
        db.QuotaBuckets.Add(historical);
        await db.SaveChangesAsync();

        var current = await Quota.ResetAsync(admin, actor, model, ["day", "week"], default);
        Assert.NotNull(current);
        Assert.Equal(3, current.Length);
        Assert.All(current, p =>
        {
            Assert.Equal(8, p.Reserved);
            Assert.Equal(p.Period == "hour" ? 40 : 0, p.Used);
            Assert.Equal(p.Limit - p.Used - 8, p.Remaining);
        });
        Assert.True(await Finish.FinishAsync(second.RequestId, second.ExecutionId, next, default));
        Assert.Equal(55, (await db.QuotaBuckets.AsNoTracking().SingleAsync(b => b.Id == historical.Id)).UsedTokens);
        Assert.Equal(51, await db.RequestAccounting.Where(a => a.ActorId == actor).SumAsync(a => a.ChargedTokens));
        var active = await db.QuotaBuckets.AsNoTracking().Where(b => b.UserId == actor && b.Id != historical.Id).ToArrayAsync();
        Assert.All(active, b =>
        {
            Assert.Equal(0, b.ReservedTokens);
            Assert.Equal(b.Period == "hour" ? 51 : 11, b.UsedTokens);
            Assert.Equal(b.Period != "hour", b.LastResetAt.HasValue);
        });
        Assert.Single(await db.AuditEvents.Where(e => e.ActorId == admin.UserId && e.Action == "quota.reset").ToArrayAsync());
    }

    [Fact]
    public async Task QuotaResetRejectsUnprivilegedAndInvalidRequests()
    {
        await Seed();
        var admin = await QuotaAdminSessionAsync();
        var otherAdmin = await QuotaAdmin();
        var user = await LifecycleActorAsync(actor);
        await Assert.ThrowsAsync<AccessDeniedException>(() => Quota.ResetAsync(user, actor, model, ["day"], default));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Quota.ResetAsync(admin, otherAdmin, model, ["week"], default));
        foreach (var periods in new string[][] { [], ["day", "day"], ["month"] })
            await Assert.ThrowsAsync<BadHttpRequestException>(() => Quota.ResetAsync(admin, actor, model, periods, default));
        Assert.Null(await Quota.ResetAsync(admin, actor, Guid.NewGuid(), ["hour"], default));
        await using var db = pg.OpenContext();
        Assert.False(await db.QuotaBuckets.AnyAsync(b => b.UserId == actor));
        Assert.False(await db.AuditEvents.AnyAsync(e => e.ActorId == admin.UserId));
    }

    [Fact]
    public async Task QuotaResetRacingFinalizationNeverLosesUsageOrReleasesTwice()
    {
        await Seed();
        var admin = await QuotaAdminSessionAsync();
        var (claim, result) = await PrepareCharge(chat, 30);
        var reset = Quota.ResetAsync(admin, actor, model, ["day"], default);
        var finish = Finish.FinishAsync(claim.RequestId, claim.ExecutionId, result, default);
        await Task.WhenAll(reset, finish);
        Assert.True(await finish);
        var snapshot = Assert.Single((await reset)!, p => p.Period == "day");
        await using var db = pg.OpenContext();
        var day = await db.QuotaBuckets.SingleAsync(b => b.UserId == actor && b.Period == "day");
        Assert.Equal(0, day.ReservedTokens);
        Assert.Equal(snapshot.Reserved == 0 ? 0 : 30, day.UsedTokens);
        Assert.Equal(30, (await db.RequestAccounting.SingleAsync(a => a.RequestId == claim.RequestId)).ChargedTokens);
    }

    [Fact]
    public async Task QuotaWarningsAreUniqueAcrossConcurrentChargesReplayAndManualReset()
    {
        await Seed();
        var admin = await QuotaAdminSessionAsync();
        var (one, a) = await PrepareCharge(chat, 50);
        var (two, b) = await PrepareCharge(other, 50);
        await Task.WhenAll(Finish.FinishAsync(one.RequestId, one.ExecutionId, a, default),
            Finish.FinishAsync(two.RequestId, two.ExecutionId, b, default));
        Assert.False(await Finish.FinishAsync(one.RequestId, one.ExecutionId, a, default));
        await using var db = pg.OpenContext();
        var warnings = from n in db.Notifications
                       join bucket in db.QuotaBuckets on n.QuotaBucketId equals bucket.Id
                       where n.RecipientId == actor && n.Kind == "quota_warning"
                       orderby bucket.Period, n.ThresholdPercent
                       select new { bucket.Period, n.ThresholdPercent };
        var rows = await warnings.ToArrayAsync();
        Assert.Equal(["day", "hour", "hour"], rows.Select(x => x.Period));
        Assert.Equal(new int?[] { 20, 10, 20 }, rows.Select(x => x.ThresholdPercent));
        await Quota.ResetAsync(admin, actor, model, ["hour", "day", "week"], default);
        var (three, c) = await PrepareCharge(chat, 100);
        Assert.True(await Finish.FinishAsync(three.RequestId, three.ExecutionId, c, default));
        Assert.Equal(3, await warnings.CountAsync());
    }
}
