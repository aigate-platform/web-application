using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Controllers;
using Gateway.Api.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Gateway.Api.Services.Generation;
using Gateway.Api.Services.Settings;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests(PostgresFixture pg) : IClassFixture<PostgresFixture>
{
    private sealed class Factory(PostgresFixture pg) : IDbContextFactory<GatewayDbContext>
    {
        public GatewayDbContext CreateDbContext() => pg.OpenContext();
    }

    private sealed class Publisher : IGenerationQueue
    {
        public int Count;
        public PublishOutcome Outcome = PublishOutcome.Published;
        public Task<PublishOutcome> PublishAsync(Guid requestId, DateTime deadline)
        {
            Interlocked.Increment(ref Count);
            return Task.FromResult(Outcome);
        }
    }

    private sealed class Binding : IFileBinding
    {
        public bool Accept;
        public int Calls;
        public Task<bool> BindAsync(Guid request, Guid actor, Guid chat, Scope scope, Guid[] files, Guid[] skills)
        {
            Calls++;
            return Task.FromResult(Accept);
        }
    }

    private readonly Binding binding = new();
    private readonly Publisher queue = new();
    private readonly Factory factory = new(pg);
    private readonly RequestFingerprint keys = new(new byte[32]);
    private readonly Guid actor = Guid.NewGuid(), model = Guid.NewGuid(), chat = Guid.NewGuid(), other = Guid.NewGuid();
    private GenerationService Api => new(factory, keys, queue, Finish, binding);
    private FinalizationService Finish => new(factory, keys);
    private ExecutionService Work => new(factory);
    private QuotaService Quota => new(factory, TimeProvider.System);
    private MessageSend Text => new("Hello", new("manual", model), [], []);
    private static User Person(Guid id) => new() { Id = id, Login = id.ToString(), DisplayName = "Test",
        PasswordHash = "test", Role = "user", MustChangePassword = false };

    private async Task Seed()
    {
        await using var db = pg.OpenContext();
        await new SettingsInitializer(db).InitializeAsync(default);
        db.Users.Add(Person(actor));
        foreach (var id in new[] { chat, other })
            db.Chats.Add(new Chat { Id = id, PersonalOwnerId = actor, CreatedBy = actor, Title = "Chat" });
        db.Models.Add(new Model { Id = model, Provider = "test", ProviderModelId = "test", DisplayName = "test",
            BaseUrl = "http://secret-host", DeploymentType = "local", TokenizerProfile = "test",
            ContextWindow = 4096, MaxInputTokens = 2048, MaxOutputTokens = 2048, Available = true });
        db.QuotaLimits.Add(new QuotaLimit { UserId = actor, ModelId = model, HourLimit = 100, DayLimit = 120, WeekLimit = 200 });
        await db.SaveChangesAsync();
    }

    private async Task<Claim> Start(Guid id)
    {
        var accepted = Assert.IsType<ServiceResult<AcceptedMessage>.Success>(
            await Api.AcceptAsync(actor, id, id.ToString(), Text, default)).Value;
        return await Work.ClaimAsync(accepted.RequestId, "worker", default);
    }

    [Fact]
    public async Task ConcurrentSendPublishesOnceAndRejectsChangedPayload()
    {
        await Seed();
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Api.AcceptAsync(actor, chat, "k", Text, default)));
        Assert.Single(results.Select(r => Assert.IsType<ServiceResult<AcceptedMessage>.Success>(r).Value.RequestId).Distinct());
        Assert.Equal(1, queue.Count);
        Assert.Equal(ServiceError.IdempotencyConflict, Assert.IsType<ServiceResult<AcceptedMessage>.Failure>(
            await Api.AcceptAsync(actor, chat, "k", Text with { Text = "changed" }, default)).Error);
        Assert.Equal(ServiceError.ChatBusy, Assert.IsType<ServiceResult<AcceptedMessage>.Failure>(
            await Api.AcceptAsync(actor, chat, "other", Text, default)).Error);
    }

    [Fact]
    public async Task ClaimAndTransitionsAreBoundToOneExecution()
    {
        await Seed();
        var c = await Start(chat);
        await Assert.ThrowsAsync<GenerationConflictException>(() => Work.ClaimAsync(c.RequestId, "worker", default));
        await Assert.ThrowsAsync<GenerationConflictException>(() => Work.StageAsync(c.RequestId, Guid.NewGuid(), "masking", null, default));
        await Work.StageAsync(c.RequestId, c.ExecutionId, "checking_quota", null, default);
        await Work.StageAsync(c.RequestId, c.ExecutionId, "masking", null, default);
        await Assert.ThrowsAsync<GenerationConflictException>(() => Work.StageAsync(c.RequestId, c.ExecutionId, "generating", null, default));
        var context = await Work.ContextAsync(c.RequestId, c.ExecutionId, default);
        Assert.Equal(c.DeadlineAt, context.DeadlineAt);
        Assert.Empty(context.History);
        Assert.Equal(Text.Text, context.Question.Text);
        Assert.DoesNotContain("secret-host", System.Text.Json.JsonSerializer.Serialize(context));
        await Assert.ThrowsAsync<AccessDeniedException>(() => new AccessService(factory).CheckAsync(
            new("read", context.Scope, Guid.NewGuid(), c.RequestId, c.ExecutionId), default));
    }

    [Fact]
    public async Task ConcurrentReservationsRespectAllPeriodsAndFailedReplacementPreservesOriginal()
    {
        await Seed();
        Claim[] jobs = [await Start(chat), await Start(other)];
        Task<QuotaResult> Reserve(Claim c, long n) => Quota.ReserveAsync(c.RequestId, c.ExecutionId, model, new(n, 10), default);
        var results = await Task.WhenAll(jobs.Select(c => Reserve(c, 50)));
        Assert.Single(results, r => r.Eligible);
        var index = Array.FindIndex(results, r => r.Eligible);
        var job = jobs[index];
        Assert.False((await Reserve(job, 100)).Eligible);
        Assert.Equal(results[index].ReservationId, (await Reserve(job, 50)).ReservationId);
        var changed = await Reserve(job, 80);
        Assert.True(changed.Eligible);
        Assert.NotEqual(results[index].ReservationId, changed.ReservationId);
        Assert.Equal(3, changed.Periods.Length);
        Assert.All(changed.Periods, p => Assert.Equal(90, p.Reserved));
        await Finish.FinishAsync(job.RequestId, job.ExecutionId, new("failed", ErrorCode: "ERROR"), default);
        Assert.True((await Reserve(jobs[1 - index], 90)).Eligible);
    }

    [Fact]
    public async Task DeadlineReleasesHoldAndLateReplyCannotChangeHistory()
    {
        await Seed();
        queue.Outcome = PublishOutcome.Unknown;
        var c = await Start(chat);
        await Quota.ReserveAsync(c.RequestId, c.ExecutionId, model, new(1, 2), default);
        await using var db = pg.OpenContext();
        await db.Requests.Where(r => r.Id == c.RequestId).ExecuteUpdateAsync(set =>
            set.SetProperty(r => r.DeadlineAt, DateTime.UtcNow.AddSeconds(-1)));
        Assert.Equal(1, await Finish.SweepAsync(default));
        Assert.Equal(0, await Finish.SweepAsync(default));
        await Assert.ThrowsAsync<GenerationConflictException>(() => Finish.FinishAsync(c.RequestId, c.ExecutionId,
            new("completed", model, Guid.NewGuid(), "provider_responded", "late"), default));
        Assert.Single(await db.Messages.Where(m => m.RequestId == c.RequestId).ToArrayAsync());
        Assert.All(await db.QuotaBuckets.Where(b => b.UserId == actor).ToArrayAsync(), b => Assert.Equal(0, b.ReservedTokens));
        Assert.Equal(1, queue.Count);
    }

    [Fact]
    public async Task RejectedQueueFailsWithoutRetry()
    {
        await Seed();
        queue.Outcome = PublishOutcome.Rejected;
        for (var i = 0; i < 2; i++)
            Assert.Equal("failed", Assert.IsType<ServiceResult<AcceptedMessage>.Success>(
                await Api.AcceptAsync(actor, chat, "key", Text, default)).Value.Status);
        Assert.Equal(1, queue.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DispatchRequiresDlpAndFinalizeIsAtomic(bool success)
    {
        await Seed();
        var c = await Start(chat);
        var context = await Work.ContextAsync(c.RequestId, c.ExecutionId, default);
        var hold = await Quota.ReserveAsync(c.RequestId, c.ExecutionId, model, new(3, 5), default);
        var gate = new DispatchInput(model, hold.ReservationId!.Value, "check", new string('a', 64), [], context.SettingsVersion, 1);
        Task<Dispatch> Send(DispatchInput input) => Work.DispatchAsync(c.RequestId, c.ExecutionId, input, default);
        await Assert.ThrowsAsync<GenerationConflictException>(() => Send(gate));
        await using var db = pg.OpenContext();
        await StoreCheck(c, ValidCheck(gate.CheckId) with { PayloadSha256 = gate.PayloadSha256 });
        await Assert.ThrowsAsync<ConfigurationChangedException>(() => Send(gate with { SettingsVersion = 9999 }));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Send(gate with { Sources = [context.Question.Source with { Version = "old" }] }));
        var dispatch = await Send(gate);
        await Assert.ThrowsAsync<GenerationConflictException>(() => Send(gate));
        await Assert.ThrowsAsync<GenerationConflictException>(() => Quota.ReserveAsync(c.RequestId, c.ExecutionId, model, new(4, 5), default));
        await Work.ObserveAsync(c.RequestId, c.ExecutionId, dispatch.DispatchId, "provider_responded", default);
        var result = new FinalResult(success ? "completed" : "failed", model, dispatch.DispatchId,
            "provider_responded", success ? "answer" : null, new(6, 8, "actual"), success ? null : "MODEL_ERROR");
        var replies = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            Finish.FinishAsync(c.RequestId, c.ExecutionId, result, default)));
        Assert.Single(replies, changed => changed);
        await Assert.ThrowsAsync<GenerationConflictException>(() =>
            Finish.FinishAsync(c.RequestId, c.ExecutionId, result with { Answer = "changed" }, default));
        var receipt = await db.RequestAccounting.SingleAsync(a => a.RequestId == c.RequestId);
        Assert.Equal(8, receipt.OutputTokens);
        Assert.Equal(success ? 14 : 0, receipt.ChargedTokens);
        Assert.Equal(success ? 2 : 1, await db.Messages.CountAsync(m => m.RequestId == c.RequestId));
        Assert.All(await db.QuotaBuckets.Where(b => b.UserId == actor).ToArrayAsync(), b =>
        {
            Assert.Equal(0, b.ReservedTokens);
            Assert.Equal(receipt.ChargedTokens, b.UsedTokens);
        });
        var state = Assert.IsType<ServiceResult<RequestState>.Success>(await Api.GetAsync(await LifecycleActorAsync(actor), c.RequestId, default)).Value;
        Assert.Equal(result.Status, state.Status);
        Assert.Equal(result.Answer, state.Answer?.Text);
    }

    [Fact]
    public async Task RemovedEditorCannotDispatchOrReadAndViewerCannotSend()
    {
        await Seed();
        await using var db = pg.OpenContext();
        var owner = Guid.NewGuid();
        var project = Guid.NewGuid();
        db.Users.Add(Person(owner));
        db.Projects.Add(new() { Id = project, OwnerId = owner, Title = "Project" });
        var member = new ProjectMember { ProjectId = project, UserId = actor, Role = "viewer" };
        db.ProjectMembers.Add(member);
        var room = await db.Chats.SingleAsync(c => c.Id == chat);
        room.PersonalOwnerId = null;
        room.ProjectId = project;
        await db.SaveChangesAsync();
        Assert.Equal(ServiceError.Forbidden, Assert.IsType<ServiceResult<AcceptedMessage>.Failure>(
            await Api.AcceptAsync(actor, chat, "viewer", Text, default)).Error);
        await using var app = await CatalogApp();
        using var ownerClient = await InboxClient(app, owner);
        var target = $"projects/{project}/members/{actor}";
        await CatalogResponse(await ownerClient.PatchAsJsonAsync(target, new { role = "editor" }));
        var c = await Start(chat);
        var context = await Work.ContextAsync(c.RequestId, c.ExecutionId, default);
        var access = new AccessService(factory);
        var probe = new AccessInput("retrieve", context.Scope, actor, Sources: [context.Question.Source,
            new SourceRef("file", Guid.NewGuid(), "v1", chat, project)]);
        Assert.All((await access.CheckAsync(probe, default)).Sources, s => Assert.True(s.Allowed));
        Assert.Equal(HttpStatusCode.NoContent, (await ownerClient.DeleteAsync(target)).StatusCode);
        var revoked = await access.CheckAsync(probe, default);
        Assert.False(revoked.Allowed);
        Assert.All(revoked.Sources, s => Assert.False(s.Allowed));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Work.DispatchAsync(c.RequestId, c.ExecutionId,
            new(model, Guid.NewGuid(), "check", new string('a', 64), [], 1, 1), default));
        Assert.IsType<ServiceResult<RequestState>.Failure>(await Api.GetAsync(await LifecycleActorAsync(actor), c.RequestId, default));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BindingPrecedesPublishAndDuplicateDoesNotBindTwice(bool accepted)
    {
        await Seed();
        binding.Accept = accepted;
        var input = Text with { FileIds = [Guid.NewGuid(), Guid.NewGuid()], SkillIds = [Guid.NewGuid()] };
        var first = Assert.IsType<ServiceResult<AcceptedMessage>.Success>(
            await Api.AcceptAsync(actor, chat, "bind", input, default)).Value;
        Assert.Equal(accepted ? "queued" : "failed", first.Status);
        await Api.AcceptAsync(actor, chat, "bind", input, default);
        Assert.Equal(1, binding.Calls);
        Assert.Equal(accepted ? 1 : 0, queue.Count);
        await using var db = pg.OpenContext();
        Assert.Equal(1, await db.Messages.CountAsync(m => m.RequestId == first.RequestId));
        if (!accepted) return;
        var c = await Work.ClaimAsync(first.RequestId, "worker", default);
        var context = await Work.ContextAsync(c.RequestId, c.ExecutionId, default);
        Assert.Equal(input.FileIds, context.FileIds);
        Assert.Equal(input.SkillIds, context.SkillIds);
        db.FileAccessRevocations.Add(new() { FileId = input.FileIds[0], ChatId = chat });
        await db.SaveChangesAsync();
        var result = await new AccessService(factory).CheckAsync(new("read", context.Scope, actor,
            Sources: input.FileIds.Select(id => new SourceRef("file", id, "v1", chat)).ToArray()), default);
        Assert.False(result.Sources[0].Allowed);
        Assert.True(result.Sources[1].Allowed);
    }

    [Fact]
    public void SundayBelongsToPreviousMondayUtc()
    {
        var periods = QuotaService.Periods(new DateTime(2026, 12, 20, 23, 59, 59, DateTimeKind.Utc), new());
        Assert.Equal(14, periods[2].Start.Day);
        Assert.All(periods, p => Assert.Equal(new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc), p.End));
    }

    [Fact]
    public async Task InternalHttpRejectsCookiesAndWrongServiceAndBindsHeadersToTheJob()
    {
        await Seed();
        var request = Assert.IsType<ServiceResult<AcceptedMessage>.Success>(
            await Api.AcceptAsync(actor, chat, "http", Text, default)).Value.RequestId;
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var file = Path.GetTempFileName();
        try
        {
            static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
            ServiceCredential[] credentials = [new("Routing", "Backend", Digest(secret), ["claim", "context", "quotas/reserve", "finalize"]),
                new("File", "Backend", Digest("file-secret"), ["claim", "sources/messages/read"]),
                new("ML", "Backend", Digest("ml-secret"), ["sources/messages/read", "sources/messages/index-status"])];
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(credentials));
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
            builder.WebHost.UseTestServer();
            builder.Configuration["Session:PublicOrigin"] = "https://ui.test";
            builder.Configuration["INBOUND_SERVICE_CREDENTIALS_FILE"] = file;
            builder.Services.AddGatewayApi();
            builder.Services.AddControllers().AddApplicationPart(typeof(HealthController).Assembly);
            builder.Services.AddScoped(_ => pg.OpenContext());
            builder.Services.AddSingleton<IDbContextFactory<GatewayDbContext>>(factory);
            builder.Services.AddGatewaySessions(builder.Configuration);
            builder.Services.AddGeneration(builder.Configuration);
            builder.Services.AddSingleton(keys);
            await using var app = builder.Build();
            app.UseGatewaySessions();
            app.MapControllers();
            await app.StartAsync();
            using var client = app.GetTestClient();
            client.BaseAddress = new Uri("https://backend.test/internal/v1/");
            client.DefaultRequestHeaders.Add("X-Trace-Id", "routing-001");
            var url = $"requests/{request}";
            var worker = new { worker_id = "worker" };
            await using var db = pg.OpenContext();
            db.Sessions.Add(app.Services.GetRequiredService<SessionTokens>().Create(actor, out var cookie));
            await db.SaveChangesAsync();
            client.DefaultRequestHeaders.Add("Cookie", $"{SessionTokens.CookieName}={cookie}");
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(url + "/claim", worker)).StatusCode);
            client.DefaultRequestHeaders.Authorization = new("Bearer", "file-secret");
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(url + "/claim", worker)).StatusCode);
            var source = await db.Messages.SingleAsync(m => m.RequestId == request);
            var index = IndexingService.Register(source, DateTime.UtcNow);
            await db.SaveChangesAsync();
            var payload = new { source_id = source.Id, version = source.Version, job_id = index.JobId, purpose = "index" };
            const string read = "sources/messages/read";
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(read, payload)).StatusCode);
            client.DefaultRequestHeaders.Authorization = new("Bearer", "ml-secret");
            var claimed = await client.PatchAsJsonAsync($"sources/messages/{source.Id}/index-status",
                new { job_id = index.JobId, version = source.Version, status = "processing" });
            Assert.Equal(HttpStatusCode.OK, claimed.StatusCode);
            var text = await client.PostAsJsonAsync(read, payload);
            Assert.Equal(HttpStatusCode.OK, text.StatusCode);
            Assert.Equal(Text.Text, (await text.Content.ReadFromJsonAsync<JsonElement>())
                .GetProperty("segments")[0].GetProperty("text").GetString());
            client.DefaultRequestHeaders.Authorization = new("Bearer", secret);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(
                "http://backend.test/internal/v1/" + url + "/claim", worker)).StatusCode);
            var first = await client.PostAsJsonAsync(url + "/claim", worker);
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            var execution = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("execution_id").GetGuid();
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(url + "/claim", worker)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(url + "/context")).StatusCode);
            client.DefaultRequestHeaders.Add("X-Request-Id", request.ToString());
            client.DefaultRequestHeaders.Add("X-Execution-Id", execution.ToString());
            var context = await client.GetFromJsonAsync<JsonElement>(url + "/context");
            Assert.Equal(actor, context.GetProperty("actor_id").GetGuid());
            Assert.Equal("routing-001", first.Headers.GetValues("X-Trace-Id").Single());
            var reserve = await client.PostAsJsonAsync("quotas/reserve", new { request_id = request, model_id = model,
                estimate = new { input_tokens = 20, output_tokens = 2 } });
            Assert.Equal(HttpStatusCode.OK, reserve.StatusCode);
            Assert.True((await reserve.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("eligible").GetBoolean());
            for (var i = 0; i < 2; i++)
            {
                var response = await client.PostAsJsonAsync(url + "/finalize", new { status = "failed",
                    error = new { code = "DLP_UNAVAILABLE", message = "error", trace_id = "routing-001" } });
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal(0, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("quota_charged").GetInt64());
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task InvestigationIsLimitedToLinkedChatUntilExpiryAndNeverGrantsWriteOrRetrieval()
    {
        await Seed();
        var c = await Start(chat);
        await using var db = pg.OpenContext();
        var moderator = Person(Guid.NewGuid());
        moderator.Role = "moderator";
        db.Users.Add(moderator);
        var incident = new Incident { RequestId = c.RequestId, ActorId = actor, Kind = "dlp_detection",
            EventKey = "event", ExpiresAt = DateTime.UtcNow.AddDays(1) };
        db.Incidents.Add(incident);
        var room = await db.Chats.SingleAsync(r => r.Id == chat);
        room.DeletedAt = DateTime.UtcNow;
        room.DeletedBy = actor;
        room.PurgeAfter = DateTime.UtcNow.AddDays(1);
        await db.SaveChangesAsync();
        var access = new AccessService(factory);
        var request = new AccessInput("investigate", new("personal", chat), moderator.Id,
            IncidentId: incident.Id, IncludeDeleted: true);
        Assert.True((await access.CheckAsync(request, default)).Allowed);
        var audit = await db.AuditEvents.SingleAsync(e => e.ActorId == moderator.Id);
        Assert.Equal(chat.ToString(), audit.TargetId);
        Assert.Equal("investigation.access", audit.Action);
        Assert.True(audit.ExpiresAt > audit.CreatedAt);
        Assert.False((await access.CheckAsync(request with { Action = "retrieve" }, default)).Allowed);
        Assert.False((await access.CheckAsync(request with { Action = "write" }, default)).Allowed);
        Assert.False((await access.CheckAsync(request with { Scope = new("personal", other) }, default)).Allowed);
        Assert.False((await access.CheckAsync(request with { IncidentId = null }, default)).Allowed);
        incident.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();
        Assert.False((await access.CheckAsync(request, default)).Allowed);
    }
}
