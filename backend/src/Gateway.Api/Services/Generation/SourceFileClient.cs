using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Gateway.Api.Services.Generation;

internal readonly record struct SourceFileKey(Guid Id, bool Knowledge);
internal sealed record SourceFile(Guid FileId, string Filename, Scope Scope, string TextStatus, string? Version);

// Only the File owner can confirm the current version and the caller's access (F02/F05).
public sealed class SourceFileClient(HttpClient http, IConfiguration config)
{
    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    internal async Task<IReadOnlyDictionary<SourceFileKey, SourceFile>> ReadAsync(
        Guid actor, IEnumerable<SourceFileKey> files, CancellationToken ct)
    {
        var result = new ConcurrentDictionary<SourceFileKey, SourceFile>();
        if (!Uri.TryCreate(config["FILE_BASE_URL"], UriKind.Absolute, out var address) ||
            address.Scheme != Uri.UriSchemeHttps || address.UserInfo.Length != 0 ||
            config["FILE_SERVICE_TOKEN_FILE"] is not { Length: > 0 } path) return result;

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            var token = (await File.ReadAllTextAsync(path, budget.Token)).Trim();
            if (string.IsNullOrEmpty(token)) return result;
            var auth = new AuthenticationHeaderValue("Bearer", token);
            var trace = Guid.NewGuid().ToString();
            var options = new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = budget.Token };
            await Parallel.ForEachAsync(files, options, async (file, cancel) =>
            {
                var route = file.Knowledge ? "knowledge" : "files";
                using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(address, $"/internal/v1/{route}/{file.Id}"));
                request.Headers.Authorization = auth;
                request.Headers.Add("X-Actor-Id", actor.ToString());
                request.Headers.Add("X-Trace-Id", trace);
                try
                {
                    using var response = await http.SendAsync(request, cancel);
                    if (response.StatusCode != HttpStatusCode.OK) return;
                    var info = await response.Content.ReadFromJsonAsync<SourceFile>(Wire, cancel);
                    if (info is { TextStatus: "ready", Scope: not null } && info.FileId == file.Id &&
                        !string.IsNullOrWhiteSpace(info.Version) && !string.IsNullOrWhiteSpace(info.Filename))
                        result[file] = info;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or
                    IOException or JsonException or OperationCanceledException or NotSupportedException or InvalidOperationException)
                {
                    // A missing or unreadable file must not hide the rest of the answer.
                }
            });
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is IOException or UnauthorizedAccessException
            or OperationCanceledException or FormatException or ArgumentException or NotSupportedException)
        {
            // Keep only fully confirmed files when the shared budget expires.
        }
        ct.ThrowIfCancellationRequested();
        return result;
    }
}
