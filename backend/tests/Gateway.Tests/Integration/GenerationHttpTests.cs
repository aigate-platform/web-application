using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gateway.Api.Auth;
using Gateway.Api.Controllers;
using Gateway.Api.Extensions;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    [Fact]
    public async Task PublicSendThroughRoutingAndDlpToPollingUsesOneExecution()
    {
        await Seed();
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
        ServiceCredential[] credentials = [new("Routing", "Backend", digest,
            ["claim", "context", "stage", "dlp-events", "quotas/reserve", "dispatch", "finalize"])];
        var file = Path.GetTempFileName();
        try
        {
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
            builder.Services.AddSingleton<IGenerationQueue>(queue);
            builder.Services.AddSingleton<IFileBinding>(binding);
            await using var app = builder.Build();
            app.UseGatewaySessions();
            app.MapControllers();
            await app.StartAsync();

            using var ui = app.GetTestClient();
            ui.BaseAddress = new Uri("https://ui.test/api/v1/");
            var tokens = app.Services.GetRequiredService<SessionTokens>();
            await using var db = pg.OpenContext();
            db.Sessions.Add(tokens.Create(actor, out var cookie));
            await db.SaveChangesAsync();
            ui.DefaultRequestHeaders.Add("Cookie", $"{SessionTokens.CookieName}={cookie}");
            ui.DefaultRequestHeaders.Add("Origin", "https://ui.test");
            ui.DefaultRequestHeaders.Add("X-CSRF-Token", tokens.CsrfToken(cookie));
            ui.DefaultRequestHeaders.Add("Idempotency-Key", "same-send");
            binding.Accept = true;
            var input = new { text = "test", model = new { mode = "manual", model_id = model },
                file_ids = new[] { Guid.NewGuid() }, skill_ids = new[] { Guid.NewGuid() } };
            var send = $"chats/{chat}/messages";
            var accepted = await ui.PostAsJsonAsync(send, input);
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            var id = (await accepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("request_id").GetGuid();
            var replay = await ui.PostAsJsonAsync(send, input);
            Assert.Equal(id, (await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("request_id").GetGuid());
            Assert.Equal(HttpStatusCode.Conflict, (await ui.PostAsJsonAsync(send, input with { text = "changed" })).StatusCode);
            Assert.Equal(1, binding.Calls);
            Assert.Equal(1, queue.Count);

            using var routing = app.GetTestClient();
            routing.BaseAddress = new Uri("https://backend.test/internal/v1/");
            routing.DefaultRequestHeaders.Add("X-Trace-Id", "b13-test");
            routing.DefaultRequestHeaders.Authorization = new("Bearer", secret);
            var path = $"requests/{id}";
            async Task<JsonElement> Post(string url, object data)
            {
                var response = await routing.PostAsJsonAsync(url, data);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                return await response.Content.ReadFromJsonAsync<JsonElement>();
            }
            var claimed = await Post(path + "/claim", new { worker_id = "test" });
            var run = claimed.GetProperty("execution_id").GetGuid();
            var check = new { check_id = "check", model_id = model, status = "done", masking_id = "mask",
                statistics = new { replacement_count = 1, triggered_rule_ids = new[] { "rule" } },
                prepared_payload = ValidCheck("check").PreparedPayload, payload_sha256 = new string('a', 64) };
            var dlp = path + "/dlp-events";
            Assert.Equal(HttpStatusCode.BadRequest, (await routing.PostAsJsonAsync(dlp, check)).StatusCode);
            routing.DefaultRequestHeaders.Add("X-Request-Id", id.ToString());
            routing.DefaultRequestHeaders.Add("X-Execution-Id", Guid.NewGuid().ToString());
            Assert.Equal(HttpStatusCode.Conflict, (await routing.PostAsJsonAsync(dlp, check)).StatusCode);
            routing.DefaultRequestHeaders.Remove("X-Execution-Id");
            routing.DefaultRequestHeaders.Add("X-Execution-Id", run.ToString());
            var context = await routing.GetFromJsonAsync<JsonElement>(path + "/context");
            Assert.Equal(input.file_ids[0], context.GetProperty("file_ids")[0].GetGuid());
            Assert.Equal(input.skill_ids[0], context.GetProperty("skill_ids")[0].GetGuid());
            var stage = await routing.PatchAsJsonAsync(path + "/stage", new { stage = "masking" });
            Assert.Equal(HttpStatusCode.OK, stage.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await routing.PostAsJsonAsync(dlp, check with { masking_id = "" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await routing.PostAsJsonAsync(dlp,
                check with { prepared_payload = JsonSerializer.SerializeToElement(new { headers = "forbidden" }) })).StatusCode);
            Assert.False(await db.DlpChecks.AnyAsync(c => c.RequestId == id));
            Assert.True((await Post(dlp, check)).GetProperty("accepted").GetBoolean());
            await Post(dlp, check);
            Assert.Equal(HttpStatusCode.Conflict, (await routing.PostAsJsonAsync(dlp, check with { masking_id = "other" })).StatusCode);
            var reserve = await Post("quotas/reserve", new { request_id = id, model_id = model,
                estimate = new { input_tokens = 3, output_tokens = 5 } });
            var dispatch = new { model_id = model, reservation_id = reserve.GetProperty("reservation_id").GetGuid(),
                check.check_id, check.payload_sha256, sources = Array.Empty<object>(),
                settings_version = context.GetProperty("settings_version").GetInt64(),
                model_config_version = context.GetProperty("models")[0].GetProperty("model_config_version").GetInt64() };
            Assert.Equal(HttpStatusCode.Conflict, (await routing.PostAsJsonAsync(path + "/dispatch",
                dispatch with { payload_sha256 = new string('b', 64) })).StatusCode);
            var authorized = await Post(path + "/dispatch", dispatch);
            var result = new { status = "completed", model_id = model, answer = "OK", delivery = "provider_responded",
                dispatch_id = authorized.GetProperty("dispatch_id").GetGuid(),
                usage = new { kind = "actual", input_tokens = 3, output_tokens = 4 } };
            await Post(path + "/finalize", result);
            await Post(path + "/finalize", result);
            queue.Outcome = PublishOutcome.Rejected;
            var poll = await ui.GetFromJsonAsync<JsonElement>(path);
            Assert.Equal("completed", poll.GetProperty("status").GetString());
            Assert.Equal("OK", poll.GetProperty("answer").GetProperty("text").GetString());
            Assert.Equal(7, (await db.RequestAccounting.SingleAsync(r => r.RequestId == id)).ChargedTokens);
            Assert.Equal(1, queue.Count);
        }
        finally { File.Delete(file); }
    }
}
