using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Controllers;
using Gateway.Api.Extensions;
using Gateway.Api.Services;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    private async Task<WebApplication> JournalApp(FileServiceClient? files = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration["Session:PublicOrigin"] = "https://ui.test";
        builder.Services.AddGatewayApi();
        builder.Services.AddControllers().AddApplicationPart(typeof(HealthController).Assembly);
        builder.Services.AddScoped(_ => pg.OpenContext());
        builder.Services.AddGatewaySessions(builder.Configuration);
        if (files != null) builder.Services.AddSingleton(files);
        builder.Services.AddSingleton(cipher);
        builder.Services.AddScoped<Gateway.Api.Services.InvestigationService>();
        var app = builder.Build();
        app.UseGatewaySessions();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }

    private async Task<HttpClient> JournalClient(WebApplication app, string role)
    {
        await using var db = pg.OpenContext();
        var staff = Person(Guid.NewGuid());
        staff.Role = role;
        db.Users.Add(staff);
        var tokens = app.Services.GetRequiredService<SessionTokens>();
        db.Sessions.Add(tokens.Create(staff.Id, out var cookie));
        await db.SaveChangesAsync();
        var client = app.GetTestClient();
        client.BaseAddress = new Uri("https://ui.test/api/v1/");
        client.DefaultRequestHeaders.Add("Cookie", $"{SessionTokens.CookieName}={cookie}");
        return client;
    }

    [Fact]
    public async Task InvestigationChecksFileScopeAndAuditsTheActualOutcome()
    {
        await Seed();
        var claim = await Start(chat);
        var incident = (await StoreCheck(claim, ValidCheck("files"))).NewIncidentId;
        Assert.NotNull(incident);
        var upload = Guid.NewGuid();
        var unrelated = Guid.NewGuid();
        var absent = Guid.NewGuid();
        object Card(Guid id, Guid room) => new { file_id = id, filename = "notes.txt", size_bytes = 4,
            media_type = "text/plain", text_status = "uploaded", index_status = "not_started",
            scope = new { kind = "personal", chat_id = room } };
        await ProxyTests.RunAsync(request =>
        {
            var uri = request.RequestUri!;
            Assert.Contains("include_deleted=true", uri.Query);
            Assert.Contains($"incident_id={incident}", uri.Query);
            Assert.NotEqual(actor.ToString(), request.Headers.GetValues("X-Actor-Id").Single());
            if (uri.AbsolutePath == "/internal/v1/files")
            {
                Assert.Contains($"chat_id={chat}", uri.Query);
                return Task.FromResult(new HttpResponseMessage { Content = JsonContent.Create(new { items = new[] { Card(upload, chat) } }) });
            }
            if (uri.AbsolutePath == $"/internal/v1/files/{absent}")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            if (uri.AbsolutePath == $"/internal/v1/files/{unrelated}")
                return Task.FromResult(new HttpResponseMessage { Content = JsonContent.Create(Card(unrelated, other)) });
            if (uri.AbsolutePath == $"/internal/v1/files/{upload}")
                return Task.FromResult(new HttpResponseMessage { Content = JsonContent.Create(Card(upload, chat)) });
            Assert.Equal($"/internal/v1/files/{upload}/preview", uri.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent("test") });
        }, async (files, _) =>
        {
            await using var app = await JournalApp(files);
            using var mod = await JournalClient(app, "moderator");
            using var admin = await JournalClient(app, "administrator");
            var route = $"security/incidents/{incident}/files";
            var page = await mod.GetFromJsonAsync<JsonElement>(route);
            Assert.Equal(upload, Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("file_id").GetGuid());
            Assert.Equal("test", await mod.GetStringAsync($"{route}/{upload}/preview"));
            await CatalogResponse(await mod.GetAsync($"{route}/{unrelated}/download"), HttpStatusCode.NotFound);
            await CatalogResponse(await mod.GetAsync($"{route}/{absent}/download"), HttpStatusCode.NotFound);
            foreach (var id in new[] { upload, unrelated, absent })
            {
                var audit = await admin.GetFromJsonAsync<JsonElement>($"admin/audit?target_kind=file&target_id={id}");
                var entry = Assert.Single(audit.GetProperty("items").EnumerateArray());
                Assert.Equal(id == upload ? "success" : "failure", entry.GetProperty("outcome").GetString());
            }
        });
    }

    [Fact]
    public async Task InvestigationScopeAloneDoesNotProveAnIndividualFileLink()
    {
        await Seed();
        var claim = await Start(chat);
        var incident = (await StoreCheck(claim, ValidCheck("scope"))).NewIncidentId;
        await using var db = pg.OpenContext();
        var moderator = Person(Guid.NewGuid());
        moderator.Role = "moderator";
        db.Users.Add(moderator);
        await db.SaveChangesAsync();
        var file = Guid.NewGuid();
        var request = new AccessInput("read", new("personal", chat), moderator.Id, IncidentId: incident,
            IncludeDeleted: true, Sources: [new("file", file, "v1", chat)]);
        var access = new AccessService(factory);
        var result = await access.CheckAsync(request, default);
        Assert.True(result.Allowed);
        Assert.False(Assert.Single(result.Sources).Allowed);

        await Finish.FinishAsync(claim.RequestId, claim.ExecutionId, new("failed", ErrorCode: "ERROR"), default);
        binding.Accept = true;
        var queued = Assert.IsType<ServiceResult<AcceptedMessage>.Success>(
            await Api.AcceptAsync(actor, chat, "attached", Text with { FileIds = [file] }, default)).Value;
        Assert.False(Assert.Single((await access.CheckAsync(request, default)).Sources).Allowed);
        await Work.ClaimAsync(queued.RequestId, "worker", default);
        Assert.True(Assert.Single((await access.CheckAsync(request, default)).Sources).Allowed);
    }

    [Fact]
    public async Task UnreadableProtectedContextIsAuditedAsFailure()
    {
        await Seed();
        var claim = await Start(chat);
        await StoreCheck(claim, ValidCheck("unreadable"));
        await using var db = pg.OpenContext();
        var payload = await db.RequestPayloads.SingleAsync(p => p.RequestId == claim.RequestId);
        payload.KeyVersion = "unknown";
        await db.SaveChangesAsync();
        await using var app = await JournalApp();
        using var admin = await JournalClient(app, "administrator");
        await CatalogResponse(await admin.GetAsync($"admin/requests/{claim.RequestId}/context"), HttpStatusCode.ServiceUnavailable);
        var audit = await admin.GetFromJsonAsync<JsonElement>($"admin/audit?action=investigation.context&target_id={claim.RequestId}");
        Assert.Equal("failure", Assert.Single(audit.GetProperty("items").EnumerateArray()).GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task JournalRoutesRequireStaffAndRestrictChatDirectoryToAdministrators()
    {
        await Seed();
        await using var app = await JournalApp();
        using var anonymous = app.GetTestClient();
        using var regular = await JournalClient(app, "user");
        using var mod = await JournalClient(app, "moderator");
        foreach (var route in new[] { "security/incidents", "security/incidents/filter-options",
                     $"security/incidents/{chat}", $"security/incidents/{chat}/chat",
                     "admin/chats", "admin/chats/filter-options", $"admin/chats/{chat}" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(regular.BaseAddress + route)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await regular.GetAsync(route)).StatusCode);
            if (route.StartsWith("admin/"))
                Assert.Equal(HttpStatusCode.Forbidden, (await mod.GetAsync(route)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await mod.GetAsync($"security/incidents/{chat}/chat")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await mod.GetAsync("security/incidents?limit=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await mod.GetAsync("security/incidents?kind=unknown")).StatusCode);
    }

    [Fact]
    public async Task JournalIncidentOptionsIncludeDisabledModelsAndOnlyUnexpiredDistinctValues()
    {
        await Seed();
        var first = await Start(chat);
        var second = await Start(other);
        var rule = Guid.NewGuid().ToString();
        var expiredRule = Guid.NewGuid().ToString();
        var incident = (await StoreCheck(first, ValidCheck("one") with { RuleIds = [rule] })).NewIncidentId;
        await StoreCheck(second, ValidCheck("two") with { RuleIds = [rule] });
        await using var db = pg.OpenContext();
        var expiredActor = Person(Guid.NewGuid());
        db.Users.Add(expiredActor);
        db.Incidents.Add(new Incident { RequestId = first.RequestId, Kind = "technical_error", EventKey = "expired",
            ActorId = expiredActor.Id, RuleIds = [expiredRule], CreatedAt = DateTime.UtcNow.AddDays(-2),
            ExpiresAt = DateTime.UtcNow.AddDays(-1) });
        (await db.Models.SingleAsync(m => m.Id == model)).Enabled = false;
        var project = new Project { Id = Guid.NewGuid(), OwnerId = actor, Title = "Outside membership" };
        db.Projects.Add(project);
        var room = await db.Chats.SingleAsync(c => c.Id == chat);
        room.PersonalOwnerId = null;
        room.ProjectId = project.Id;
        await db.SaveChangesAsync();

        await using var app = await JournalApp();
        using var mod = await JournalClient(app, "moderator");
        using var admin = await JournalClient(app, "administrator");
        const string url = "security/incidents";
        foreach (var client in new[] { mod, admin })
        {
            var options = await client.GetFromJsonAsync<JsonElement>(url + "/filter-options");
            Assert.Equal("Test", Assert.Single(options.GetProperty("users").EnumerateArray(),
                u => u.GetProperty("user_id").GetGuid() == actor).GetProperty("display_name").GetString());
            Assert.Equal("test", Assert.Single(options.GetProperty("models").EnumerateArray(),
                m => m.GetProperty("model_id").GetGuid() == model).GetProperty("display_name").GetString());
            Assert.Single(options.GetProperty("rules").EnumerateArray(), r => r.GetProperty("rule_id").GetString() == rule);
            Assert.DoesNotContain(expiredRule, options.GetRawText());
            Assert.DoesNotContain(expiredActor.Id.ToString(), options.GetRawText());
            Assert.DoesNotContain("secret-host", options.GetRawText());
        }
        var path = $"{url}?user_id={actor}&model_id={model}&kind=masking&rule_id={rule}&limit=1";
        var page = await mod.GetFromJsonAsync<JsonElement>(path);
        var cursor = page.GetProperty("next_cursor").GetGuid();
        var next = await mod.GetFromJsonAsync<JsonElement>($"{path}&cursor={cursor}");
        var row = Assert.Single(next.GetProperty("items").EnumerateArray());
        Assert.False(next.TryGetProperty("next_cursor", out _));
        Assert.NotEqual(cursor, row.GetProperty("incident_id").GetGuid());
        Assert.Equal("Test", row.GetProperty("user_display_name").GetString());
        Assert.Equal("test", row.GetProperty("model_display_name").GetString());
        var detail = await mod.GetFromJsonAsync<JsonElement>($"{url}/{incident}");
        Assert.Equal("test", detail.GetProperty("incident").GetProperty("model_display_name").GetString());
        Assert.Equal("Hello", detail.GetProperty("original_message").GetProperty("text").GetString());
        var linked = await mod.GetFromJsonAsync<JsonElement>($"{url}/{incident}/chat");
        Assert.Equal(project.Title, linked.GetProperty("project_name").GetString());
        room.DeletedAt = DateTime.UtcNow.AddDays(-2);
        room.DeletedBy = actor;
        room.PurgeAfter = DateTime.UtcNow.AddDays(-1);
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Gone, (await mod.GetAsync($"{url}/{incident}/chat")).StatusCode);
        var retained = await mod.GetFromJsonAsync<JsonElement>($"{url}/{incident}");
        Assert.Equal(JsonValueKind.Null, retained.GetProperty("original_message").ValueKind);
        Assert.False(retained.GetProperty("context_available").GetBoolean());
        var former = await db.Users.SingleAsync(u => u.Id == actor);
        former.DeletedAt = DateTime.UtcNow;
        former.Login = former.PasswordHash = null;
        await db.SaveChangesAsync();
        var anonymized = await mod.GetFromJsonAsync<JsonElement>($"{url}/{incident}");
        Assert.Equal(JsonValueKind.Null, anonymized.GetProperty("incident").GetProperty("user_display_name").ValueKind);
        var filters = await mod.GetFromJsonAsync<JsonElement>(url + "/filter-options");
        Assert.Equal(JsonValueKind.Null, Assert.Single(filters.GetProperty("users").EnumerateArray(),
            u => u.GetProperty("user_id").GetGuid() == actor).GetProperty("display_name").ValueKind);
    }

    [Fact]
    public async Task JournalChatOptionsIgnoreMembershipAndExcludePersonalEmptyAndPurgedProjects()
    {
        await Seed();
        await using var db = pg.OpenContext();
        var project = new Project { Id = Guid.NewGuid(), OwnerId = actor, Title = "Research" };
        var empty = new Project { Id = Guid.NewGuid(), OwnerId = actor, Title = "Empty" };
        var old = new Project { Id = Guid.NewGuid(), OwnerId = actor, Title = "Expired" };
        db.Projects.AddRange(project, empty, old);
        var now = DateTime.UtcNow;
        Chat Room(Project p, DateTime? purge) => new() { Id = Guid.NewGuid(), ProjectId = p.Id,
            CreatedBy = actor, Title = "Research chat", UpdatedAt = now, DeletedBy = purge.HasValue ? actor : null,
            DeletedAt = purge.HasValue ? now.AddDays(-2) : null, PurgeAfter = purge };
        var archived = Room(project, now.AddDays(1));
        db.Chats.AddRange(Room(project, null), archived, Room(old, now.AddDays(-1)));
        await db.SaveChangesAsync();
        await using var app = await JournalApp();
        using var admin = await JournalClient(app, "administrator");
        const string url = "admin/chats";
        var response = await admin.GetAsync(url + "/filter-options");
        Assert.True(response.Headers.CacheControl?.NoStore);
        var options = await response.Content.ReadFromJsonAsync<JsonElement>();
        var projects = options.GetProperty("projects").EnumerateArray();
        Assert.Equal(project.Title, Assert.Single(projects, p => p.GetProperty("project_id").GetGuid() == project.Id)
            .GetProperty("project_name").GetString());
        Assert.DoesNotContain(projects, p => p.GetProperty("project_id").GetGuid() == old.Id ||
            p.GetProperty("project_id").GetGuid() == empty.Id);
        var path = $"{url}?project_id={project.Id}&user_id={actor}&q=research&limit=1";
        var page = await admin.GetFromJsonAsync<JsonElement>(path);
        var cursor = page.GetProperty("next_cursor").GetGuid();
        var next = await admin.GetFromJsonAsync<JsonElement>($"{path}&cursor={cursor}");
        var row = Assert.Single(next.GetProperty("items").EnumerateArray());
        Assert.NotEqual(cursor, row.GetProperty("chat_id").GetGuid());
        Assert.Equal("Research", row.GetProperty("project_name").GetString());
        var deleted = await admin.GetFromJsonAsync<JsonElement>(path + "&deleted=true");
        Assert.Equal(archived.Id, Assert.Single(deleted.GetProperty("items").EnumerateArray()).GetProperty("chat_id").GetGuid());
        var card = await admin.GetFromJsonAsync<JsonElement>($"{url}/{archived.Id}");
        Assert.Equal("Research", card.GetProperty("project_name").GetString());
        var personal = await admin.GetFromJsonAsync<JsonElement>($"{url}/{chat}");
        Assert.Equal(JsonValueKind.Null, personal.GetProperty("project_name").ValueKind);
        Assert.True(await db.AuditEvents.AnyAsync(e => e.Action == "chats.filters"));
    }
}
