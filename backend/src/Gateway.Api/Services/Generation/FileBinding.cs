using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gateway.Api.Services.Generation;

public interface IFileBinding
{
    Task<bool> BindAsync(Guid request, Guid actor, Guid chat, Scope scope, Guid[] files, Guid[] skills);
}

internal sealed class FileBinding(HttpClient client, IConfiguration config) : IFileBinding
{
    private sealed record BindReceipt([property: JsonPropertyName("file_ids")] Guid[] FileIds);
    private sealed record Skill([property: JsonPropertyName("skill_id")] Guid SkillId);

    public async Task<bool> BindAsync(Guid request, Guid actor, Guid chat, Scope scope, Guid[] files, Guid[] skills)
    {
        if (!Uri.TryCreate(config["FILE_BASE_URL"], UriKind.Absolute, out var address) ||
            address.Scheme != Uri.UriSchemeHttps || address.UserInfo.Length != 0 ||
            config["FILE_SERVICE_TOKEN_FILE"] is not { Length: > 0 } path) return false;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = timeout.Token;
        try
        {
            var token = (await File.ReadAllTextAsync(path, ct)).Trim();
            if (string.IsNullOrEmpty(token)) return false;
            HttpRequestMessage Create(HttpMethod method, string route)
            {
                var message = new HttpRequestMessage(method, new Uri(address, "/internal/v1/" + route));
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                message.Headers.Add("X-Trace-Id", request.ToString());
                return message;
            }

            foreach (var id in skills)
            {
                using var query = Create(HttpMethod.Get, $"skills/{id}");
                query.Headers.Add("X-Actor-Id", actor.ToString());
                using var result = await client.SendAsync(query, ct);
                if (!result.IsSuccessStatusCode || (await result.Content.ReadFromJsonAsync<Skill>(ct))?.SkillId != id)
                    return false;
            }
            if (files.Length == 0) return true;
            using var bind = Create(HttpMethod.Post, "files/bind");
            bind.Content = JsonContent.Create(new { request_id = request, actor_id = actor, chat_id = chat,
                scope, file_ids = files }, options: new JsonSerializerOptions(JsonSerializerDefaults.Web)
                { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower });
            using var response = await client.SendAsync(bind, ct);
            if (!response.IsSuccessStatusCode) return false;
            var receipt = await response.Content.ReadFromJsonAsync<BindReceipt>(ct);
            return receipt?.FileIds != null && receipt.FileIds.SequenceEqual(files);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException
            or IOException or UnauthorizedAccessException or FormatException or NotSupportedException)
        {
            return false;
        }
    }
}
