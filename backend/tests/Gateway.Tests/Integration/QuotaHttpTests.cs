using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Gateway.Api.Services.Generation;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    private static string QuotaUrl(Guid userId) => $"admin/users/{userId}/quotas";
    private object DayReset => new { model_id = model, periods = new[] { "day" } };
    private static object TestLimits => new { hour = 5, day = 25, week = 300 };

    [Fact]
    public async Task QuotaOperationsRejectRevokedSessionEvenWithAnotherLiveSession()
    {
        await Seed();
        var stale = await QuotaAdminSessionAsync();
        await LifecycleActorAsync(stale.UserId);
        await using var db = pg.OpenContext();
        await db.Sessions.Where(s => s.Id == stale.SessionId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, s => s.CreatedAt));

        await Assert.ThrowsAsync<AccessDeniedException>(() => Quota.ListMineAsync(stale, default));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Quota.ListForAdminAsync(stale, actor, default));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Quota.SetAsync(stale, actor, model, new(1, 2, 3), default));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Quota.ResetAsync(stale, actor, model, ["day"], default));
        Assert.Equal(100, (await db.QuotaLimits.SingleAsync(l => l.UserId == actor)).HourLimit);
        Assert.False(await db.QuotaBuckets.AnyAsync(b => b.UserId == actor));
        Assert.False(await db.AuditEvents.AnyAsync(e => e.ActorId == stale.UserId));
    }

    [Fact]
    public async Task QuotaHttpAssignsThreePeriodsAndIsolatesPersonalReads()
    {
        await Seed();
        var target = Guid.NewGuid();
        var adminId = await QuotaAdmin();
        await using var db = pg.OpenContext();
        db.Users.Add(Person(target));
        await db.SaveChangesAsync();
        await using var app = await CatalogApp();
        using var admin = await InboxClient(app, adminId);
        using var user = await InboxClient(app, target);
        var path = QuotaUrl(target);
        var empty = await CatalogResponse(await user.GetAsync("me/quotas"));
        Assert.Empty(empty.GetProperty("items").EnumerateArray());
        var created = await CatalogResponse(await admin.PutAsJsonAsync($"{path}/{model}", TestLimits));
        Assert.Equal(model, created.GetProperty("model_id").GetGuid());
        var periods = created.GetProperty("periods").EnumerateArray().ToArray();
        Assert.Equal(["hour", "day", "week"], periods.Select(p => p.GetProperty("period").GetString()));
        Assert.Equal([5L, 25L, 300L], periods.Select(p => p.GetProperty("limit").GetInt64()));
        Assert.All(periods, p =>
        {
            Assert.Equal(0, p.GetProperty("used").GetInt64());
            Assert.Equal(0, p.GetProperty("reserved").GetInt64());
            Assert.Equal(p.GetProperty("limit").GetInt64(), p.GetProperty("remaining").GetInt64());
            Assert.Equal(DateTimeKind.Utc, p.GetProperty("starts_at").GetDateTime().Kind);
            Assert.False(string.IsNullOrEmpty(p.GetProperty("period_id").GetString()));
        });
        Assert.Equal(DayOfWeek.Monday, periods[2].GetProperty("starts_at").GetDateTime().DayOfWeek);
        var mine = await CatalogResponse(await user.GetAsync("me/quotas"));
        var theirs = await CatalogResponse(await admin.GetAsync(path));
        Assert.Equal(mine.GetRawText(), theirs.GetRawText());
        Assert.Equal(created.GetRawText(), Assert.Single(mine.GetProperty("items").EnumerateArray()).GetRawText());
        Assert.False(await db.QuotaBuckets.AnyAsync(b => b.UserId == target));
        var actions = await db.AuditEvents.Where(e => e.ActorId == adminId && e.TargetId == target.ToString())
            .Select(e => e.Action).ToListAsync();
        Assert.Contains("quota.set", actions);
        Assert.Contains("quota.read", actions);
    }

    [Fact]
    public async Task QuotaHttpConcurrentFirstAssignmentsStoreOneConsistentSetOfLimits()
    {
        await Seed();
        var target = Guid.NewGuid();
        var adminId = await QuotaAdmin();
        await using var db = pg.OpenContext();
        db.Users.Add(Person(target));
        await db.SaveChangesAsync();
        await using var app = await CatalogApp();
        using var admin = await InboxClient(app, adminId);
        var path = $"{QuotaUrl(target)}/{model}";
        var replies = await Task.WhenAll(Enumerable.Range(1, 3).Select(i =>
            admin.PutAsJsonAsync(path, new { hour = i, day = 10 * i, week = 70 * i })));
        foreach (var response in replies) await CatalogResponse(response);
        var row = await db.QuotaLimits.SingleAsync(q => q.UserId == target && q.ModelId == model);
        Assert.InRange(row.HourLimit, 1, 3);
        Assert.Equal(10 * row.HourLimit, row.DayLimit);
        Assert.Equal(70 * row.HourLimit, row.WeekLimit);
        Assert.Equal(3, await db.AuditEvents.CountAsync(e => e.ActorId == adminId && e.Action == "quota.set"));
    }

    [Fact]
    public async Task QuotaHttpLoweringLimitsAndResetKeepUsageHistoryAndActiveReservations()
    {
        await Seed();
        var (first, result) = await PrepareCharge(chat, 40);
        await Finish.FinishAsync(first.RequestId, first.ExecutionId, result, default);
        var (second, next) = await PrepareCharge(other, 11);
        await using var app = await CatalogApp();
        using var admin = await InboxClient(app, await QuotaAdmin());
        var path = QuotaUrl(actor);
        var updated = await CatalogResponse(await admin.PutAsJsonAsync($"{path}/{model}", TestLimits));
        var periods = updated.GetProperty("periods").EnumerateArray().ToArray();
        Assert.Equal([0L, 0L, 252L], periods.Select(p => p.GetProperty("remaining").GetInt64()));
        Assert.All(periods, p => Assert.Equal(40, p.GetProperty("used").GetInt64()));
        await CatalogResponse(await admin.PutAsJsonAsync($"{path}/{model}", TestLimits));
        await using var db = pg.OpenContext();
        Assert.Equal(4, await db.Notifications.CountAsync(n => n.RecipientId == actor && n.Kind == "quota_warning"));
        var reset = await CatalogResponse(await admin.PostAsJsonAsync($"{path}/reset", DayReset));
        Assert.Equal(model, reset.GetProperty("model_id").GetGuid());
        Assert.All(reset.GetProperty("periods").EnumerateArray(), p =>
        {
            Assert.Equal(8, p.GetProperty("reserved").GetInt64());
            Assert.Equal(p.GetProperty("period").GetString() == "day" ? 0 : 40, p.GetProperty("used").GetInt64());
        });
        Assert.True(await Finish.FinishAsync(second.RequestId, second.ExecutionId, next, default));
        Assert.Equal(51, await db.RequestAccounting.Where(a => a.ActorId == actor).SumAsync(a => a.ChargedTokens));
        Assert.All(await db.QuotaBuckets.Where(b => b.UserId == actor).ToArrayAsync(), b =>
        {
            Assert.Equal(0, b.ReservedTokens);
            Assert.Equal(b.Period == "day" ? 11 : 51, b.UsedTokens);
        });
    }

    [Fact]
    public async Task QuotaHttpRequiresAdministratorAndCsrfAndProtectsAllAdministratorAccounts()
    {
        await Seed();
        var adminId = await QuotaAdmin();
        var primary = Person(Guid.NewGuid());
        primary.Role = "administrator";
        primary.IsPrimaryAdmin = true;
        await using var db = pg.OpenContext(owner: true);
        db.Users.Add(primary);
        await db.SaveChangesAsync();
        await using var app = await CatalogApp();
        using var admin = await InboxClient(app, adminId);
        using var root = await InboxClient(app, primary.Id);
        using var user = await InboxClient(app, actor);
        using var moderator = await JournalClient(app, "moderator");
        using var guest = app.GetTestClient();
        var path = QuotaUrl(actor);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(user.BaseAddress + "me/quotas")).StatusCode);
        foreach (var client in new[] { user, moderator })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"{path}/{model}", TestLimits)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"{path}/reset", DayReset)).StatusCode);
        }
        foreach (var id in new[] { adminId, primary.Id, await QuotaAdmin() })
        {
            await CatalogResponse(await admin.PutAsJsonAsync($"{QuotaUrl(id)}/{model}", TestLimits), HttpStatusCode.Forbidden);
            await CatalogResponse(await admin.PostAsJsonAsync($"{QuotaUrl(id)}/reset", DayReset), HttpStatusCode.Forbidden);
        }
        await CatalogResponse(await root.PutAsJsonAsync($"{QuotaUrl(adminId)}/{model}", TestLimits));
        await CatalogResponse(await root.PostAsJsonAsync($"{QuotaUrl(adminId)}/reset", DayReset));
        admin.DefaultRequestHeaders.Remove("X-CSRF-Token");
        await CatalogResponse(await admin.PutAsJsonAsync($"{path}/{model}", TestLimits), HttpStatusCode.Forbidden);
        await CatalogResponse(await admin.PostAsJsonAsync($"{path}/reset", DayReset), HttpStatusCode.Forbidden);
        Assert.False(await db.AuditEvents.AnyAsync(e => e.ActorId == adminId));
    }

    [Fact]
    public async Task QuotaHttpRejectsInvalidLimitsPeriodsAndMissingTargetsWithoutWrites()
    {
        await Seed();
        var adminId = await QuotaAdmin();
        await using var app = await CatalogApp();
        using var admin = await InboxClient(app, adminId);
        var path = QuotaUrl(actor);
        foreach (var body in new[]
        {
            """{"hour":1,"day":2}""", """{"hour":1,"day":2,"week":-1}""",
            """{"Hour":1,"day":2,"week":3}""", """{"hour":1,"day":2,"week":3,"hour":4}""",
            """{"hour":1,"day":"2","week":3}""", """{"hour":1,"day":2,"week":3,"used":0}""",
            """{"hour":null,"day":2,"week":3}""", """{"hour":1.5,"day":2,"week":3}"""
        })
            await CatalogResponse(await admin.PutAsync($"{path}/{model}",
                new StringContent(body, Encoding.UTF8, "application/json")), HttpStatusCode.BadRequest);

        foreach (var periods in new string[][] { [], ["hour", "hour"], ["month"], ["DAY"] })
            await CatalogResponse(await admin.PostAsJsonAsync($"{path}/reset", new { model_id = model, periods }),
                HttpStatusCode.BadRequest);
        await CatalogResponse(await admin.PostAsJsonAsync($"{path}/reset", new { MODEL_ID = model, periods = new[] { "day" } }),
            HttpStatusCode.BadRequest);
        var missing = QuotaUrl(Guid.NewGuid());
        await CatalogResponse(await admin.GetAsync(missing), HttpStatusCode.NotFound);
        await CatalogResponse(await admin.PutAsJsonAsync($"{missing}/{model}", TestLimits), HttpStatusCode.NotFound);
        await CatalogResponse(await admin.PutAsJsonAsync($"{path}/{Guid.NewGuid()}", TestLimits), HttpStatusCode.NotFound);
        await CatalogResponse(await admin.PostAsJsonAsync($"{path}/reset",
            new { model_id = Guid.NewGuid(), periods = new[] { "day" } }), HttpStatusCode.NotFound);
        await using var db = pg.OpenContext();
        Assert.Equal(100, (await db.QuotaLimits.SingleAsync(l => l.UserId == actor)).HourLimit);
        Assert.False(await db.AuditEvents.AnyAsync(e => e.ActorId == adminId));
        Assert.False(await db.QuotaBuckets.AnyAsync(b => b.UserId == actor));
    }
}
