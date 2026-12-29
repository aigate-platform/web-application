using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed partial class GenerationTests
{
    private sealed class FileMetadataStub(Guid viewer, Guid file, Guid library, Scope scope) : HttpMessageHandler
    {
        public int FileCalls;
        public int KnowledgeCalls;
        public string Mode = "ok";
        public Func<CancellationToken, Task>? BeforeReply;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal($"Bearer {ProviderSecret}", request.Headers.Authorization?.ToString());
            Assert.Equal(viewer.ToString(), request.Headers.GetValues("X-Actor-Id").Single());
            Assert.True(Guid.TryParse(request.Headers.GetValues("X-Trace-Id").Single(), out _));
            Assert.False(request.Headers.Contains("Cookie"));
            var knowledge = request.RequestUri!.AbsoluteUri == $"https://files.test/internal/v1/knowledge/{library}";
            if (knowledge) Interlocked.Increment(ref KnowledgeCalls);
            else
            {
                Assert.Equal($"https://files.test/internal/v1/files/{file}", request.RequestUri.AbsoluteUri);
                Interlocked.Increment(ref FileCalls);
                if (BeforeReply != null) await BeforeReply(ct);
                if (Mode == "denied") return new(HttpStatusCode.Forbidden);
                if (Mode == "timeout") throw new TaskCanceledException();
                if (Mode == "malformed") return new(HttpStatusCode.OK) { Content = new StringContent("{") };
            }
            var reported = knowledge ? new Scope("knowledge") : Mode switch
            {
                "moved" => new Scope("personal", Guid.NewGuid()),
                "unbound" => new Scope("personal"),
                _ => scope
            };
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    file_id = knowledge ? library : file, filename = knowledge ? "Guide.pdf" : "Notes.txt",
                    media_type = knowledge ? "application/pdf" : "text/plain", size_bytes = 12,
                    scope = new { kind = reported.Kind, chat_id = reported.ChatId, project_id = reported.ProjectId },
                    version = !knowledge && Mode == "newer" ? "v2" : "v1", text_status = "ready", index_status = "indexed",
                    href = "https://unsafe.invalid/", private_field = ProviderSecret
                })
            };
        }
    }

    private async Task<Guid> CompleteWithSources(Guid file, Guid library)
    {
        binding.Accept = true;
        var accepted = Assert.IsType<ServiceResult<AcceptedMessage>.Success>(
            await Api.AcceptAsync(actor, chat, "file-ref", Text with { FileIds = [file] }, default)).Value;
        var c = await Work.ClaimAsync(accepted.RequestId, "worker", default);
        var context = await Work.ContextAsync(c.RequestId, c.ExecutionId, default);
        var linked = new SourceRef("file", file, "v1", chat, context.Scope.ProjectId,
            JsonSerializer.SerializeToElement(new { start_char = 1, end_char = 7, private_field = "unexpected" }));
        SourceRef[] sources = [linked, context.Question.Source, new("file", library, "v1"),
            linked with { Locator = JsonSerializer.SerializeToElement(new { start_char = 9 }) }];
        var check = ValidCheck("file-check");
        await StoreCheck(c, check);
        var hold = await Quota.ReserveAsync(c.RequestId, c.ExecutionId, model, new(3, 5), default);
        var dispatch = await Work.DispatchAsync(c.RequestId, c.ExecutionId,
            new(model, hold.ReservationId!.Value, check.CheckId, check.PayloadSha256!, sources, context.SettingsVersion, 1), default);
        Assert.True(await Finish.FinishAsync(c.RequestId, c.ExecutionId, new("completed", model, dispatch.DispatchId,
            "provider_responded", "answer", new(4, 6, "actual"), Sources: sources), default));
        return c.RequestId;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnswerSourcesRejectSessionRevokedDuringFileLookup(bool history)
    {
        await Seed();
        var file = Guid.NewGuid();
        var library = Guid.NewGuid();
        var id = await CompleteWithSources(file, library);
        var token = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(token, ProviderSecret);
            var config = new ConfigurationManager { ["FILE_BASE_URL"] = "https://files.test", ["FILE_SERVICE_TOKEN_FILE"] = token };
            var stub = new FileMetadataStub(actor, file, library, new Scope("personal", chat));
            using var http = new HttpClient(stub);
            await using var app = await CatalogApp(sourceFiles: new SourceFileClient(http, config));
            using var client = await InboxClient(app, actor);
            stub.BeforeReply = async ct =>
            {
                await using var db = pg.OpenContext();
                await new SessionRepository(db).RevokeAsync(actor, null, DateTime.UtcNow, ct);
            };
            var path = history ? $"chats/{chat}/messages" : $"requests/{id}";
            var response = await CatalogResponse(await client.GetAsync(path), HttpStatusCode.Forbidden);
            Assert.Equal(1, stub.FileCalls);
            Assert.False(response.TryGetProperty("answer", out _));
            Assert.False(response.TryGetProperty("items", out _));
        }
        finally { File.Delete(token); }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task AnswerSourcesRecheckFilesForTheCurrentViewer(bool history, bool shared)
    {
        await Seed();
        var viewer = actor;
        var scope = new Scope("personal", chat);
        if (shared)
        {
            var project = Guid.NewGuid();
            viewer = Guid.NewGuid();
            await using var db = pg.OpenContext();
            db.Users.Add(Person(viewer));
            db.Projects.Add(new() { Id = project, OwnerId = actor, Title = "Shared" });
            db.ProjectMembers.Add(new() { ProjectId = project, UserId = viewer, Role = "viewer" });
            var room = await db.Chats.SingleAsync(r => r.Id == chat);
            room.PersonalOwnerId = null;
            room.ProjectId = project;
            await db.SaveChangesAsync();
            scope = new Scope("project", ProjectId: project);
        }
        var file = Guid.NewGuid();
        var library = Guid.NewGuid();
        var id = await CompleteWithSources(file, library);
        var path = history ? $"chats/{chat}/messages" : $"requests/{id}";
        var token = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(token, ProviderSecret);
            var config = new ConfigurationManager { ["FILE_BASE_URL"] = "https://files.test", ["FILE_SERVICE_TOKEN_FILE"] = token };
            var stub = new FileMetadataStub(viewer, file, library, scope);
            using var http = new HttpClient(stub);
            await using var app = await CatalogApp(sourceFiles: new SourceFileClient(http, config));
            using var client = await InboxClient(app, viewer);
            async Task<JsonElement[]> Read()
            {
                var response = await CatalogResponse(await client.GetAsync(path));
                var answer = history ? response.GetProperty("items").EnumerateArray()
                    .Single(m => m.GetProperty("role").GetString() == "assistant") : response.GetProperty("answer");
                Assert.Equal("answer", answer.GetProperty("text").GetString());
                Assert.DoesNotContain("unsafe.invalid", answer.GetRawText());
                Assert.DoesNotContain("private_field", answer.GetRawText());
                return answer.GetProperty("sources").EnumerateArray().ToArray();
            }

            var links = await Read();
            Assert.Equal(1, stub.FileCalls);
            Assert.Equal(1, stub.KnowledgeCalls);
            Assert.Equal(4, links.Length);
            Assert.Equal(file, links[0].GetProperty("source_id").GetGuid());
            Assert.Equal(chat, links[0].GetProperty("chat_id").GetGuid());
            if (shared) Assert.Equal(scope.ProjectId, links[0].GetProperty("project_id").GetGuid());
            Assert.Equal("Notes.txt", links[0].GetProperty("label").GetString());
            var href = shared ? $"/files?scope=project&project_id={scope.ProjectId}&file_id={file}" : $"/files?file_id={file}";
            Assert.Equal(href, links[0].GetProperty("href").GetString());
            Assert.Equal(1, links[0].GetProperty("locator").GetProperty("start_char").GetInt32());
            Assert.Equal("message", links[1].GetProperty("kind").GetString());
            Assert.Equal(library, links[2].GetProperty("source_id").GetGuid());
            Assert.False(links[2].TryGetProperty("chat_id", out _));
            Assert.False(links[2].TryGetProperty("project_id", out _));
            Assert.Equal($"/files?scope=knowledge&file_id={library}", links[2].GetProperty("href").GetString());
            Assert.Equal(9, links[3].GetProperty("locator").GetProperty("start_char").GetInt32());

            foreach (var mode in new[] { "newer", "moved", "unbound", "denied", "timeout", "malformed" })
            {
                stub.Mode = mode;
                var filtered = await Read();
                Assert.Equal(2, filtered.Length);
                Assert.Equal("message", filtered[0].GetProperty("kind").GetString());
                Assert.Equal(library, filtered[1].GetProperty("source_id").GetGuid());
            }

            stub.Mode = "ok";
            stub.BeforeReply = async ct =>
            {
                // Simulate a revocation while File checks access. The API must not hold access_gate here.
                await using var db = pg.OpenContext();
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                await db.LockAccessAsync(ct);
                if (shared)
                    await db.ProjectMembers.Where(m => m.ProjectId == scope.ProjectId && m.UserId == viewer).ExecuteDeleteAsync(ct);
                else
                    db.FileAccessRevocations.Add(new() { FileId = file, ChatId = chat });
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            };
            if (shared) await CatalogResponse(await client.GetAsync(path), HttpStatusCode.NotFound);
            else
            {
                Assert.Equal(2, (await Read()).Length);
                var calls = stub.FileCalls;
                Assert.Equal(2, (await Read()).Length);
                Assert.Equal(calls, stub.FileCalls);
                File.Delete(token);
                Assert.Equal("message", Assert.Single(await Read()).GetProperty("kind").GetString());
            }
        }
        finally { File.Delete(token); }
    }
}
