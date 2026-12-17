using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway.Api.Services.Generation;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class FileBindingTests
{
    private sealed class FileServer(Guid skill, Guid actor, Guid chat, Guid file, bool mismatch) : HttpMessageHandler
    {
        public int Count { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Count++;
            Assert.Equal("Bearer test-only", request.Headers.Authorization?.ToString());
            Assert.True(request.Headers.Contains("X-Trace-Id"));
            if (request.Method == HttpMethod.Get)
            {
                Assert.Equal($"/internal/v1/skills/{skill}", request.RequestUri!.AbsolutePath);
                Assert.Equal(actor.ToString(), request.Headers.GetValues("X-Actor-Id").Single());
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { skill_id = skill }) };
            }
            Assert.Equal("/internal/v1/files/bind", request.RequestUri!.AbsolutePath);
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            Assert.Equal(chat, body.GetProperty("scope").GetProperty("chat_id").GetGuid());
            Assert.Equal(actor, body.GetProperty("actor_id").GetGuid());
            Assert.Equal(file, body.GetProperty("file_ids")[0].GetGuid());
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { file_ids = new[] { mismatch ? Guid.NewGuid() : file } }) };
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ValidatesSkillOwnerAndExactBindReceipt(bool mismatch)
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "test-only");
            var config = new ConfigurationManager { ["FILE_BASE_URL"] = "https://file.test", ["FILE_SERVICE_TOKEN_FILE"] = path };
            var actor = Guid.NewGuid();
            var chat = Guid.NewGuid();
            var file = Guid.NewGuid();
            var skill = Guid.NewGuid();
            using var server = new FileServer(skill, actor, chat, file, mismatch);
            using var client = new HttpClient(server);
            var binder = new FileBinding(client, config);
            var result = await binder.BindAsync(Guid.NewGuid(), actor, chat, new("personal", chat), [file], [skill]);
            Assert.Equal(!mismatch, result);
            Assert.Equal(2, server.Count);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
