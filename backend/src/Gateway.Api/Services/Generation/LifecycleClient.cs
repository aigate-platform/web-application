using System.Net.Http.Headers;
using System.Text.Json;
using Gateway.DataAccess.Repositories;

namespace Gateway.Api.Services.Generation;

internal sealed class LifecycleClient(HttpClient http, IConfiguration config) : ILifecycleClient
{
    public async Task<LifecycleReceipt?> SendAsync(LifecycleParticipant service, LifecycleCommand command, CancellationToken ct)
    {
        var file = service == LifecycleParticipant.File;
        // F03 needs the verified actor only for an explicit file deletion. Scheduled cleanup is a system call.
        var explicitDelete = file && command is { TargetKind: "file", Action: "hide" };
        if (explicitDelete && (command.ActorId == null || command.ActorId == Guid.Empty)) return null;
        var name = file ? "FILE" : "ML";
        if (!Uri.TryCreate(config[name + "_BASE_URL"], UriKind.Absolute, out var address) ||
            address.Scheme != Uri.UriSchemeHttps || address.UserInfo.Length != 0 ||
            config[name + "_SERVICE_TOKEN_FILE"] is not { Length: > 0 } path) return null;
        try
        {
            var token = (await File.ReadAllTextAsync(path, ct)).Trim();
            if (token.Length == 0) return null;
            var route = file ? "/internal/v1/files/lifecycle" : "/internal/v1/index/lifecycle";
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(address, route));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add("X-Trace-Id", command.OperationId.ToString());
            request.Content = JsonContent.Create(new
            {
                operation = command,
                actor_id = explicitDelete ? command.ActorId : null
            }, options: LifecycleService.Wire);
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<LifecycleReceipt>(LifecycleService.Wire, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or JsonException or
            OperationCanceledException or IOException or UnauthorizedAccessException or FormatException or NotSupportedException)
        {
            return null;
        }
    }
}
