using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Entities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    private static readonly DateTime UsageMonday = new(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc);
    private const string UsageRange = "from=2026-03-01T23:59:50Z&to=2026-03-02T00:00:00Z";

    // Accounting rows intentionally have no chat or request, as after content cleanup.
    private static RequestAccounting UsageReceipt(Guid owner, Guid? modelId, DateTime acceptedAt,
        string status, string kind = "unknown", long? input = null, long? output = null, bool attempted = true) =>
        new()
        {
            ActorId = owner, ModelId = modelId, RequestId = Guid.NewGuid(), AcceptedAt = acceptedAt,
            FinishedAt = status is "completed" or "failed" ? acceptedAt.AddSeconds(30) : null,
            Status = status, Attempted = attempted, UsageKind = kind, InputTokens = input, OutputTokens = output,
            ChargedTokens = status == "completed" ? (input ?? 0) + (output ?? 0) : 0,
            IdempotencyDigest = RandomNumberGenerator.GetBytes(32), PayloadFingerprint = new byte[32]
        };

    [Fact]
    public async Task UsageRetainsManualModelButNotUnresolvedAutoOnEarlyQueueFailure()
    {
        await Seed();
        queue.Outcome = PublishOutcome.Rejected;
        var manual = Assert.IsType<ServiceResult<AcceptedMessage>.Success>(
            await Api.AcceptAsync(actor, chat, "manual", Text, default)).Value;
        var auto = Assert.IsType<ServiceResult<AcceptedMessage>.Success>(
            await Api.AcceptAsync(actor, other, "auto", Text with { Model = new("auto", null) }, default)).Value;
        Assert.Equal("failed", manual.Status);
        Assert.Equal("failed", auto.Status);
        await using var app = await JournalApp();
        using var client = await InboxClient(app, actor);
        var path = $"me/usage?from={manual.AcceptedAt.AddSeconds(-1):O}&to={auto.AcceptedAt.AddSeconds(1):O}&group_by=day";
        var all = await client.GetFromJsonAsync<JsonElement>(path);
        var rows = all.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, rows.Length);
        Assert.Single(rows, r => r.GetProperty("model_id").ValueKind == JsonValueKind.Null);
        var filtered = await client.GetFromJsonAsync<JsonElement>($"{path}&model_id={model}");
        var row = Assert.Single(filtered.GetProperty("items").EnumerateArray());
        Assert.Equal(model, row.GetProperty("model_id").GetGuid());
        Assert.Equal(1, row.GetProperty("failed_requests").GetInt32());
        Assert.Equal(0, row.GetProperty("unknown_usage_requests").GetInt32());
    }

    [Fact]
    public async Task UsageCountsFailedAttemptWithUnchargedEstimateAsUnknown()
    {
        await Seed();
        var (claim, dispatched) = await PrepareCharge(chat, 0);
        var failed = new FinalResult("failed", model, dispatched.DispatchId, "attempted_unknown",
            Usage: new(3, 5, "estimated"), ErrorCode: "MODEL_TIMEOUT");
        Assert.True(await Finish.FinishAsync(claim.RequestId, claim.ExecutionId, failed, default));
        await using var db = pg.OpenContext();
        var receipt = await db.RequestAccounting.SingleAsync(a => a.RequestId == claim.RequestId);
        Assert.True(receipt.Attempted);
        Assert.Equal("estimated", receipt.UsageKind);
        Assert.Equal(0, receipt.ChargedTokens);

        await using var app = await JournalApp();
        using var user = await InboxClient(app, actor);
        using var admin = await InboxClient(app, await QuotaAdmin());
        var range = $"from={receipt.AcceptedAt:O}&to={receipt.AcceptedAt.AddSeconds(1):O}&group_by=hour&model_id={model}";
        var personal = await user.GetFromJsonAsync<JsonElement>($"me/usage?{range}");
        var organization = await admin.GetFromJsonAsync<JsonElement>($"admin/usage?{range}&user_id={actor}");
        foreach (var report in new[] { personal, organization })
        {
            var row = Assert.Single(report.GetProperty("items").EnumerateArray());
            Assert.Equal(1, row.GetProperty("failed_requests").GetInt64());
            Assert.Equal(1, row.GetProperty("unknown_usage_requests").GetInt64());
            Assert.Equal(0, row.GetProperty("estimated_input_tokens").GetInt64());
            Assert.Equal(0, row.GetProperty("estimated_output_tokens").GetInt64());
            Assert.Equal(0, row.GetProperty("actual_input_tokens").GetInt64());
            Assert.Equal(0, row.GetProperty("actual_output_tokens").GetInt64());
        }
    }

    [Fact]
    public async Task UsageRechecksAdministratorBeforeReadingOrganizationData()
    {
        await Seed();
        await using var db = pg.OpenContext();
        var stale = (await LifecycleActorAsync(actor)) with { Role = "administrator" };
        var service = new UsageService(db, stale, new EphemeralDataProtectionProvider(), TimeProvider.System);
        var query = new UsageQuery { From = "2026-03-01T00:00:00Z", To = "2026-03-02T00:00:00Z", GroupBy = "hour" };
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.OrganizationAsync(query, null, default));
        Assert.False(await db.AuditEvents.AnyAsync(e => e.ActorId == actor));
    }

    [Fact]
    public async Task UsageReportsRejectRevokedSessionAfterAuthentication()
    {
        await Seed();
        var stale = await QuotaAdminSessionAsync();
        await using var db = pg.OpenContext();
        await db.Sessions.Where(s => s.Id == stale.SessionId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, s => s.CreatedAt));
        var service = new UsageService(db, stale, new EphemeralDataProtectionProvider(), TimeProvider.System);
        var query = new UsageQuery { From = "2026-03-01T00:00:00Z", To = "2026-03-02T00:00:00Z", GroupBy = "hour" };
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.PersonalAsync(query, default));
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.OrganizationAsync(query, null, default));
        Assert.False(await db.AuditEvents.AnyAsync(e => e.ActorId == stale.UserId));
    }

    [Fact]
    public async Task UsageHandlesSubMicrosecondBoundariesInAnOffsetTimeZone()
    {
        await Seed();
        await using var db = pg.OpenContext();
        db.RequestAccounting.AddRange(
            UsageReceipt(actor, model, UsageMonday, "completed", "actual", 1, 0),
            UsageReceipt(actor, model, UsageMonday.AddMicroseconds(1), "completed", "actual", 2, 0));
        await db.SaveChangesAsync();
        await using var app = await JournalApp();
        using var client = await InboxClient(app, actor);
        var report = await client.GetFromJsonAsync<JsonElement>(
            "me/usage?from=2026-03-02T03:00:00.0000001%2B03:00&to=2026-03-02T03:00:00.0000011%2B03:00&group_by=day");
        var row = Assert.Single(report.GetProperty("items").EnumerateArray());
        Assert.Equal(2, row.GetProperty("actual_input_tokens").GetInt64());
        Assert.Equal(UsageMonday, row.GetProperty("starts_at").GetDateTime());
    }

    [Fact]
    public async Task UsageSeparatesChargesFromFailedAttemptsAndUsesAcceptanceTime()
    {
        await Seed();
        await using var db = pg.OpenContext();
        var start = UsageMonday.AddSeconds(-10);
        db.RequestAccounting.AddRange(
            UsageReceipt(actor, model, start.AddSeconds(-1), "completed", "actual", 99, 99),
            UsageReceipt(actor, model, start, "completed", "actual", 6, 2),
            UsageReceipt(actor, model, start.AddSeconds(1), "completed", "estimated", 9, 4),
            UsageReceipt(actor, model, start.AddSeconds(2), "failed", "actual", 88, 88),
            UsageReceipt(actor, model, start.AddSeconds(3), "failed"),
            UsageReceipt(actor, model, start.AddSeconds(4), "queued", attempted: false),
            UsageReceipt(actor, null, start.AddSeconds(5), "failed", attempted: false),
            UsageReceipt(actor, model, UsageMonday, "completed", "actual", 77, 77));
        await db.SaveChangesAsync();

        await using var app = await JournalApp();
        using var client = await InboxClient(app, actor);
        var path = $"me/usage?{UsageRange}&group_by=week";
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var report = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(start, report.GetProperty("from").GetDateTime());
        Assert.Equal(UsageMonday, report.GetProperty("to").GetDateTime());
        Assert.Equal("week", report.GetProperty("group_by").GetString());
        Assert.False(report.TryGetProperty("next_cursor", out _));
        var items = report.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, items.Length);
        var auto = Assert.Single(items, row => row.GetProperty("model_id").ValueKind == JsonValueKind.Null);
        Assert.Equal(1, auto.GetProperty("failed_requests").GetInt32());
        Assert.Equal(0, auto.GetProperty("unknown_usage_requests").GetInt32());
        var row = Assert.Single(items, i => i.GetProperty("model_id").GetString() == model.ToString());
        Assert.Equal(UsageMonday.AddDays(-7), row.GetProperty("starts_at").GetDateTime());
        Assert.Equal(UsageMonday, row.GetProperty("ends_at").GetDateTime());
        Assert.Equal(6, row.GetProperty("actual_input_tokens").GetInt64());
        Assert.Equal(2, row.GetProperty("actual_output_tokens").GetInt64());
        Assert.Equal(9, row.GetProperty("estimated_input_tokens").GetInt64());
        Assert.Equal(4, row.GetProperty("estimated_output_tokens").GetInt64());
        Assert.Equal(1, row.GetProperty("unknown_usage_requests").GetInt64());
        Assert.Equal(5, row.GetProperty("accepted_requests").GetInt64());
        Assert.Equal(2, row.GetProperty("completed_requests").GetInt64());
        Assert.Equal(2, row.GetProperty("failed_requests").GetInt64());

        Assert.NotNull(await Quota.ResetAsync(await QuotaAdminSessionAsync(), actor, model, ["day"], default));
        var after = await client.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(report.GetRawText(), after.GetRawText());
    }

    [Fact]
    public async Task UsageAdministratorCanReadTotalsAndFilterButPersonalScopeCannotBeOverridden()
    {
        await Seed();
        var adminId = await QuotaAdmin();
        await using var db = pg.OpenContext();
        var at = UsageMonday.AddSeconds(-1);
        db.RequestAccounting.AddRange(
            UsageReceipt(actor, model, at, "completed", "actual", 11, 12),
            UsageReceipt(adminId, model, at, "completed", "actual", 3, 4),
            UsageReceipt(actor, null, at, "failed", attempted: false));
        await db.SaveChangesAsync();
        await using var app = await JournalApp();
        using var user = await InboxClient(app, actor);
        using var admin = await InboxClient(app, adminId);
        using var moderator = await JournalClient(app, "moderator");
        using var anonymous = app.GetTestClient();
        var suffix = $"usage?{UsageRange}&group_by=day&model_id={model}";
        var path = "admin/" + suffix;
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(user.BaseAddress + "me/" + suffix)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await moderator.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.GetAsync($"me/{suffix}&user_id={adminId}")).StatusCode);
        var empty = await moderator.GetFromJsonAsync<JsonElement>("me/" + suffix);
        Assert.Empty(empty.GetProperty("items").EnumerateArray());
        var own = await user.GetFromJsonAsync<JsonElement>("me/" + suffix);
        Assert.Equal(11, Assert.Single(own.GetProperty("items").EnumerateArray()).GetProperty("actual_input_tokens").GetInt64());
        var all = await admin.GetFromJsonAsync<JsonElement>(path);
        var total = Assert.Single(all.GetProperty("items").EnumerateArray());
        Assert.False(total.TryGetProperty("user_id", out _));
        Assert.Equal(UsageMonday.AddDays(-1), total.GetProperty("starts_at").GetDateTime());
        Assert.Equal(14, total.GetProperty("actual_input_tokens").GetInt64());
        Assert.Equal(16, total.GetProperty("actual_output_tokens").GetInt64());
        Assert.Equal(2, total.GetProperty("accepted_requests").GetInt64());
        var filtered = await admin.GetFromJsonAsync<JsonElement>($"{path}&user_id={actor}");
        var row = Assert.Single(filtered.GetProperty("items").EnumerateArray());
        Assert.Equal(actor, row.GetProperty("user_id").GetGuid());
        Assert.Equal(11, row.GetProperty("actual_input_tokens").GetInt64());
        var reads = await db.AuditEvents.Where(e => e.ActorId == adminId && e.Action == "usage.read").ToListAsync();
        Assert.Contains(reads, e => e.TargetId == actor.ToString());
        Assert.Contains(reads, e => e.TargetId == "organization");
    }

    [Fact]
    public async Task UsageCursorSupportsNullModelAndTimeTiesAndIsBoundToCallerAndFilters()
    {
        await Seed();
        await using var db = pg.OpenContext();
        db.RequestAccounting.AddRange(
            UsageReceipt(actor, model, UsageMonday.AddHours(-2), "completed", "actual", 1, 2),
            UsageReceipt(actor, model, UsageMonday.AddHours(-1), "completed", "actual", 3, 4),
            UsageReceipt(actor, null, UsageMonday.AddHours(-1), "failed", attempted: false));
        await db.SaveChangesAsync();
        await using var app = await JournalApp();
        using var client = await InboxClient(app, actor);
        using var another = await JournalClient(app, "user");
        const string path = "me/usage?from=2026-03-01T22:00:00.000Z&to=2026-03-02T00:00:00Z&group_by=hour&limit=1";
        var first = await client.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(JsonValueKind.Null, Assert.Single(first.GetProperty("items").EnumerateArray()).GetProperty("model_id").ValueKind);
        var next = path + "&cursor=" + first.GetProperty("next_cursor").GetString();
        Assert.Equal(HttpStatusCode.BadRequest, (await another.GetAsync(next)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(next + $"&model_id={model}")).StatusCode);
        var second = await client.GetFromJsonAsync<JsonElement>(next);
        var item = Assert.Single(second.GetProperty("items").EnumerateArray());
        Assert.Equal(model, item.GetProperty("model_id").GetGuid());
        Assert.Equal(UsageMonday.AddHours(-1), item.GetProperty("starts_at").GetDateTime());
        var third = await client.GetFromJsonAsync<JsonElement>(path + "&cursor=" + second.GetProperty("next_cursor").GetString());
        Assert.Equal(UsageMonday.AddHours(-2), Assert.Single(third.GetProperty("items").EnumerateArray())
            .GetProperty("starts_at").GetDateTime());
        Assert.False(third.TryGetProperty("next_cursor", out _));
    }

    [Fact]
    public async Task UsageRejectsMissingMalformedAndAmbiguousParameters()
    {
        await Seed();
        await using var app = await JournalApp();
        using var admin = await InboxClient(app, await QuotaAdmin());
        const string valid = UsageRange + "&group_by=hour";
        foreach (var parameters in new[] {
            UsageRange, UsageRange + "&group_by=month", "group_by=day",
            "from=2026-03-02T00:00:00Z&to=2026-03-01T23:59:50Z&group_by=day",
            "from=2026-03-02&to=2026-03-03&group_by=day",
            valid + "&cursor=invalid", valid + "&user_id=", valid + "&model_id=bad",
            valid + "&limit=101", valid + "&limit=0", valid + "&group_by=week", valid + "&query.user_id=abc" })
        {
            using var invalid = await admin.GetAsync("admin/usage?" + parameters);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
    }
}
