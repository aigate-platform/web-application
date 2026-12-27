using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Services.Generation;
using Gateway.Api.Services.Settings;
using Gateway.DataAccess.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    [Fact]
    public async Task CatalogSeedIsRepeatableAndNeverOverwritesLimitsOrExposesCredentials()
    {
        await Seed();
        var keys = new ProviderKeys(RandomNumberGenerator.GetBytes(32));
        await using var db = pg.OpenContext();
        await DemoModels.SeedAsync(db, keys, [actor], default);
        var limit = await db.QuotaLimits.SingleAsync(l => l.UserId == actor && l.ModelId == DemoModels.External);
        limit.WeekLimit = 77;
        await db.SaveChangesAsync();
        await DemoModels.SeedAsync(db, keys, [actor], default);
        Assert.Equal(77, (await db.QuotaLimits.AsNoTracking().SingleAsync(l => l.UserId == actor &&
            l.ModelId == DemoModels.External)).WeekLimit);
        Assert.Equal(2, await db.Models.CountAsync(m => m.Provider == "Q1 demo"));
        await using var app = await JournalApp();
        using var client = await InboxClient(app, actor);
        var response = await client.GetFromJsonAsync<JsonElement>("models");
        Assert.True(response.GetProperty("auto_available").GetBoolean());
        Assert.DoesNotContain("api_key", response.GetRawText());
        Assert.DoesNotContain("synthetic-only", response.GetRawText());
        Assert.DoesNotContain("base_url", response.GetRawText());
        foreach (var id in new[] { DemoModels.Local, DemoModels.External })
            Assert.Contains(response.GetProperty("items").EnumerateArray(), m => m.GetProperty("model_id").GetGuid() == id);
    }

    [Fact]
    public async Task CatalogValidatesProfileVersionKeyBindingAndAdminAccess()
    {
        await Seed();
        var admin = await QuotaAdmin();
        var keys = new ProviderKeys(RandomNumberGenerator.GetBytes(32));
        var config = new ConfigurationManager();
        var profile = config.GetSection("Catalog:Profiles:0");
        profile["BaseUrl"] = "https://provider.invalid/v1";
        profile["ProviderModelId"] = "test";
        profile["DeploymentType"] = "external";
        profile["TokenizerProfile"] = "demo";
        profile["ContextWindow"] = "8192";
        var service = new ModelCatalogService(factory, keys, config);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var input = JsonSerializer.SerializeToElement(new { provider = "demo", deployment_type = "external",
            provider_model_id = "test", base_url = profile["BaseUrl"], display_name = "Example",
            tokenizer_profile = "demo", enabled = true, context_window = 8192, max_input_tokens = 5000,
            max_output_tokens = 1000, generation_parameters = new { }, api_key = token, price_rub_per_token = 0.01m });
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.CreateAsync(actor, input, default));
        var id = (await service.CreateAsync(admin, input, default)).ModelId;
        var at = DateTime.UtcNow.AddSeconds(-1);
        Assert.True(await service.ObserveAsync(id, 1, true, at, default));
        Assert.False(await service.ObserveAsync(id, 1, false, at.AddSeconds(-1), default));
        Task<ModelAdmin?> Update(object change) => service.UpdateAsync(admin, id, JsonSerializer.SerializeToElement(change), default);
        Assert.False((await Update(new { display_name = "Renamed" }))!.Available);
        Assert.False(await service.ObserveAsync(id, 1, false, DateTime.UtcNow, default));
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Update(new { provider = "other" }));
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Update(new { base_url = "https://other.invalid/v1" }));
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Update(new { base_url = "https://other.invalid/v1", api_key = token }));
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Update(new { price_rub_per_token = 0.000000001m }));
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Update(new { generation_parameters = new { stream = true } }));
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Update(new { context_window = 10000 }));
        await using var db = pg.OpenContext();
        var record = await db.Models.AsNoTracking().SingleAsync(m => m.Id == id);
        Assert.Equal(token, keys.Open(record));
        Assert.Equal(2, record.ConfigVersion);
        Assert.False(record.Available);
        Assert.True(await service.ObserveAsync(id, 2, true, DateTime.UtcNow.AddMilliseconds(-10), default));
        record.Id = Guid.NewGuid();
        Assert.ThrowsAny<CryptographicException>(() => keys.Open(record));
        Assert.DoesNotContain(token, string.Join(" ", await db.AuditEvents.Where(e => e.ActorId == admin)
            .Select(e => e.SafeDetails).ToArrayAsync()));
    }

    [Fact]
    public async Task CatalogSettingsPatchIsAtomicAndSeedPreservesChanges()
    {
        await Seed();
        var admin = await QuotaAdmin();
        await using var db = pg.OpenContext();
        var initial = await db.GatewaySettings.AsNoTracking().SingleAsync();
        var settings = new GatewaySettingsService(factory);
        Task<AdminSettings> Patch(Guid owner, object value) => settings.UpdateAsync(owner, JsonSerializer.SerializeToElement(value), default);
        await Assert.ThrowsAsync<AccessDeniedException>(() => Patch(actor, new { system_prompt = "updated" }));
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Patch(admin, new { quota_timezone = "GMT" }));
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Patch(admin,
            new { system_prompt = "ignored", quota_warning_percentages = new[] { 10, 10 } }));
        Assert.Equal("synthetic", (await Patch(admin, new { system_prompt = "synthetic" })).SystemPrompt);
        Assert.Equal(initial.ConfigVersion + 1, (await db.GatewaySettings.AsNoTracking().SingleAsync()).ConfigVersion);
        Assert.False(await new SettingsInitializer(db).InitializeAsync(default));
        Assert.Equal("synthetic", (await db.GatewaySettings.AsNoTracking().SingleAsync()).SystemPrompt);
        await Patch(admin, new { system_prompt = initial.SystemPrompt });
    }

    private async Task<HttpClient> InboxClient(Microsoft.AspNetCore.Builder.WebApplication app, Guid id)
    {
        await using var db = pg.OpenContext();
        var session = app.Services.GetRequiredService<SessionTokens>();
        db.Sessions.Add(session.Create(id, out var cookie));
        await db.SaveChangesAsync();
        var client = app.GetTestClient();
        client.BaseAddress = new Uri("https://ui.test/api/v1/");
        client.DefaultRequestHeaders.Add("Cookie", $"{SessionTokens.CookieName}={cookie}");
        client.DefaultRequestHeaders.Add("Origin", "https://ui.test");
        client.DefaultRequestHeaders.Add("X-CSRF-Token", session.CsrfToken(cookie));
        return client;
    }

    [Fact]
    public async Task InboxPagingReadOwnershipRolesAndCsrf()
    {
        await Seed();
        var admin = await QuotaAdmin();
        var job = await Start(chat);
        await Quota.ReserveAsync(job.RequestId, job.ExecutionId, model, new(1, 2), default);
        await StoreCheck(job, ValidCheck("detected"));
        await using var db = pg.OpenContext();
        var bucket = await db.QuotaBuckets.SingleAsync(b => b.UserId == actor && b.Period == "day");
        foreach (var threshold in new[] { 20, 10 })
            db.Notifications.Add(new Notification { RecipientId = actor, Kind = "quota_warning",
                ThresholdPercent = threshold, QuotaBucketId = bucket.Id });
        await db.SaveChangesAsync();
        await using var app = await JournalApp();
        using var client = await InboxClient(app, actor);
        using var staff = await InboxClient(app, admin);
        var staffPage = await staff.GetFromJsonAsync<JsonElement>("notifications");
        Assert.Equal("dlp_masking", staffPage.GetProperty("items")[0].GetProperty("kind").GetString());
        var first = await client.GetFromJsonAsync<JsonElement>("notifications?limit=1&unread_only=true");
        var cursor = first.GetProperty("next_cursor").GetGuid();
        var item = first.GetProperty("items")[0];
        Assert.Equal(model, item.GetProperty("model_id").GetGuid());
        Assert.StartsWith("day:", item.GetProperty("period_id").GetString());
        var path = $"notifications/{cursor}";
        var payload = new { read = true };
        Assert.Equal(HttpStatusCode.NotFound, (await staff.PatchAsJsonAsync(path, payload)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync(path, new { read = false })).StatusCode);
        async Task<DateTime> Mark()
        {
            var reply = await client.PatchAsJsonAsync(path, payload);
            reply.EnsureSuccessStatusCode();
            return (await reply.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("read_at").GetDateTime();
        }
        Assert.Equal(await Mark(), await Mark());
        var next = await client.GetFromJsonAsync<JsonElement>($"notifications?unread_only=true&cursor={cursor}");
        Assert.Single(next.GetProperty("items").EnumerateArray());
        client.DefaultRequestHeaders.Remove("X-CSRF-Token");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync(path, payload)).StatusCode);
        (await db.Users.SingleAsync(u => u.Id == admin)).Role = "user";
        await db.SaveChangesAsync();
        var demoted = await staff.GetFromJsonAsync<JsonElement>("notifications");
        Assert.Empty(demoted.GetProperty("items").EnumerateArray());
    }
}
