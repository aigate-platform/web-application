using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway.Api.Services;
using Gateway.Api.Services.Generation;
using Gateway.Api.Workers;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class FileLifecycleContractTests
{
    private sealed class Receiver : HttpMessageHandler
    {
        internal readonly List<(string Route, JsonElement Body)> Calls = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            Calls.Add((request.RequestUri!.AbsolutePath, body));
            var id = body.GetProperty("operation").GetProperty("operation_id").GetGuid();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { operation_id = id, completed = true })
            };
        }
    }

    [Fact]
    public async Task OnlyExplicitFileHideSendsTheActorToFile()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "test-only");
            var config = new ConfigurationManager
            {
                ["FILE_BASE_URL"] = "https://file.test", ["FILE_SERVICE_TOKEN_FILE"] = path,
                ["ML_BASE_URL"] = "https://ml.test", ["ML_SERVICE_TOKEN_FILE"] = path
            };
            var receiver = new Receiver();
            using var http = new HttpClient(receiver);
            var client = new LifecycleClient(http, config);
            var now = DateTime.UtcNow;
            var actor = Guid.NewGuid();
            var hide = new LifecycleCommand(Guid.NewGuid(), "hide", "file", Guid.NewGuid(),
                Guid.NewGuid(), null, now, now.AddDays(30), actor);
            Assert.Null(await client.SendAsync(LifecycleParticipant.File, hide with { ActorId = null }, default));
            Assert.Empty(receiver.Calls);
            foreach (var command in new[] { hide, hide with { Action = "purge", OperationId = Guid.NewGuid() } })
            {
                foreach (var service in new[] { LifecycleParticipant.File, LifecycleParticipant.Ml })
                {
                    var receipt = await client.SendAsync(service, command, default);
                    Assert.Equal(command.OperationId, receipt?.OperationId);
                    var (route, body) = receiver.Calls[^1];
                    var file = service == LifecycleParticipant.File;
                    Assert.Equal(file ? "/internal/v1/files/lifecycle" : "/internal/v1/index/lifecycle", route);
                    if (file && command.Action == "hide")
                    {
                        Assert.Equal(actor, body.GetProperty("actor_id").GetGuid());
                        Assert.Equal(2, body.EnumerateObject().Count());
                    }
                    else Assert.Single(body.EnumerateObject());
                    var operation = body.GetProperty("operation");
                    Assert.False(operation.TryGetProperty("actor_id", out _));
                    Assert.Equal(command.Action, operation.GetProperty("action").GetString());
                    Assert.Equal("file", operation.GetProperty("target_kind").GetString());
                    Assert.Equal(hide.TargetId, operation.GetProperty("target_id").GetGuid());
                }
            }
        }
        finally { File.Delete(path); }
    }
}

public sealed partial class GenerationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LostKnowledgeDeleteAckIsAuditedAndNeverRepeatsDelete(bool gone)
    {
        await Seed();
        var admin = (await LifecycleActorAsync(await QuotaAdmin())) with { Role = "administrator" };
        var document = Guid.NewGuid();
        var deletes = 0;
        await using var db = pg.OpenContext();
        await ProxyTests.RunAsync(request =>
        {
            Assert.Equal($"/internal/v1/knowledge/{document}", request.RequestUri!.AbsolutePath);
            if (request.Method == HttpMethod.Delete)
            {
                deletes++;
                throw new TaskCanceledException();
            }
            Assert.Equal(HttpMethod.Get, request.Method);
            if (gone && deletes > 0) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Gone));
            return Task.FromResult(new HttpResponseMessage
            {
                Content = JsonContent.Create(new { file_id = document, filename = "doc.txt", size_bytes = 12,
                    media_type = "text/plain", text_status = "ready", index_status = "indexed",
                    scope = new { kind = "knowledge" } })
            });
        }, async (client, _) =>
        {
            var service = new FileAccessService(db, admin, new ChatRepository(db), client,
                new JournalReader(db, admin), new SessionRepository(db), TimeProvider.System);
            var ex = await Assert.ThrowsAsync<PeerException>(() => service.DeleteAsync(document, true, default));
            Assert.Equal(504, ex.Status);
        });
        Assert.Equal(1, deletes);
        Assert.Equal(gone, await db.FileAccessRevocations.AnyAsync(r => r.FileId == document && r.ChatId == null));
        var audit = await db.AuditEvents.SingleAsync(a => a.Action == "knowledge.delete" && a.TargetId == document.ToString());
        Assert.Equal("failure", Gateway.Api.Controllers.Api.AuditController.Outcome(audit.SafeDetails));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FilePurgeWaitsForActiveAttachmentOrSourceAndKeepsChat(bool source)
    {
        await Seed();
        var user = await LifecycleActorAsync(actor);
        var file = Guid.NewGuid();
        var request = await Start(chat);
        await using var db = pg.OpenContext();
        if (source)
            db.RequestSources.Add(new RequestSource { RequestId = request.RequestId, SourceKind = "file",
                SourceId = file, Version = "v1", ChatId = chat });
        else db.RequestFiles.Add(new RequestFile { RequestId = request.RequestId, FileId = file });
        await db.SaveChangesAsync();
        await ProxyTests.RunAsync(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { file_id = file, filename = "note.txt", size_bytes = 2,
                media_type = "text/plain", text_status = "ready", index_status = "indexed",
                scope = new { kind = "personal", chat_id = chat } })
        }), async (client, _) =>
        {
            var access = new FileAccessService(db, user, new ChatRepository(db), client,
                new JournalReader(db, user), new SessionRepository(db), TimeProvider.System);
            await access.DeleteAsync(file, false, default);
        });

        var service = new LifecycleService(factory, TimeProvider.System);
        var peers = new Participants();
        await LifecycleWorker.ProcessAsync(factory, peers, default);
        var hide = peers.Calls.Where(c => c.TargetId == file).ToArray();
        Assert.Equal(2, hide.Length);
        Assert.Equal(actor, hide[0].ActorId);
        await MakeDue(file);
        await service.ScheduleAsync(default);
        var purges = db.LifecycleOperations.AsNoTracking().Where(o => o.TargetId == file && o.Action == "purge");
        Assert.False(await purges.AnyAsync());

        await Finish.FinishAsync(request.RequestId, request.ExecutionId, new("failed", ErrorCode: "ERROR"), default);
        await Task.WhenAll(service.ScheduleAsync(default), service.ScheduleAsync(default));
        await LifecycleWorker.ProcessAsync(factory, peers, default);
        Assert.Equal("completed", (await purges.SingleAsync()).State);
        Assert.True(await db.Chats.AnyAsync(c => c.Id == chat && c.DeletedAt == null));
        Assert.True(await db.FileAccessRevocations.AnyAsync(v => v.FileId == file && v.ChatId == null));
    }
}
