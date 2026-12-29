using System.Net.Http.Headers;
using System.Text.Json;
using Gateway.Api.Mappings;
using Gateway.Api.Services.Generation;
using Gateway.Api.Services.Settings;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Gateway.Api.Services;

public sealed class PeerException(int status) : Exception
{
    public int Status { get; } = status;
}

public sealed class PeerErrorsAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        if (context.Exception is not PeerException e) return;
        context.Result = ApiErrors.FromStatus(e.Status).Result(context.HttpContext);
        context.ExceptionHandled = true;
    }
}

public abstract class ServiceClient(HttpClient http, IConfiguration config, string name,
    ILogger<ServiceClient>? logger)
{
    internal static TimeSpan Budget(string key) =>
        TimeSpan.FromSeconds(SettingsInitializer.Profile.GetProperty("timeouts_seconds").GetProperty(key).GetInt32());

    protected static CancellationTokenSource Deadline(CancellationToken ct, bool upload = false)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(ct);
        source.CancelAfter(Budget(upload ? "upload" : "internal_http"));
        return source;
    }

    protected async Task<HttpResponseMessage> SendAsync(HttpMethod method, string route, Guid? actor,
        HttpContent? content, CancellationToken ct)
    {
        using var request = new HttpRequestMessage { Method = method, Content = content };
        if (!Uri.TryCreate(config[name + "_BASE_URL"], UriKind.Absolute, out var address) ||
            address.Scheme != Uri.UriSchemeHttps || address.UserInfo.Length != 0 ||
            config[name + "_SERVICE_TOKEN_FILE"] is not { Length: > 0 } path) throw new PeerException(503);
        try
        {
            var token = (await File.ReadAllTextAsync(path, ct)).Trim();
            if (token.Length == 0) throw new PeerException(503);
            request.RequestUri = new Uri(address, "/internal/v1/" + route);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var trace = System.Diagnostics.Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString();
            request.Headers.Add("X-Trace-Id", trace);
            if (actor.HasValue) request.Headers.Add("X-Actor-Id", actor.ToString());
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.IsSuccessStatusCode) return response;
            var status = (int)response.StatusCode;
            response.Dispose();
            logger?.LogWarning("{Service} returned {StatusCode} TraceId={TraceId}", name, status, trace);
            throw new PeerException(status is 400 or 403 or 404 or 409 or 410 or 413 or 415 or 422 or 429 or 504
                ? status : 503);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new PeerException(504); }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or FormatException)
        { throw new PeerException(503); }
    }

    internal async Task<T> ReadAsync<T>(HttpMethod method, string route, Guid? actor, HttpContent? body, CancellationToken ct)
        where T : class
    {
        using var timeout = Deadline(ct, body is MultipartFormDataContent);
        try
        {
            using var response = await SendAsync(method, route, actor, body, timeout.Token);
            await response.Content.LoadIntoBufferAsync(8 * 1024 * 1024, timeout.Token);
            return await response.Content.ReadFromJsonAsync<T>(LifecycleService.Wire, timeout.Token)
                ?? throw new PeerException(503);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new PeerException(504); }
        catch (Exception ex) when (ex is JsonException or HttpRequestException or IOException or NotSupportedException)
        { throw new PeerException(503); }
    }

    internal static JsonContent Json(object value) => JsonContent.Create(value, options: LifecycleService.Wire);
}

public sealed class DlpServiceClient(HttpClient http, IConfiguration config, ILogger<ServiceClient>? logger = null)
    : ServiceClient(http, config, "DLP", logger);
public sealed class FileServiceClient(HttpClient http, IConfiguration config, ILogger<ServiceClient>? logger = null)
    : ServiceClient(http, config, "FILE", logger)
{
    internal Task<FileCard> UploadAsync(IFormFile file, Guid actor, FileScope? scope, CancellationToken ct)
    {
        var form = new MultipartFormDataContent();
        if (scope != null) form.Add(Json(new { actor_id = actor, scope }), "metadata");
        var stream = new StreamContent(file.OpenReadStream());
        stream.Headers.ContentType = MediaTypeHeaderValue.TryParse(file.ContentType, out var type)
            ? type : new MediaTypeHeaderValue("application/octet-stream");
        form.Add(stream, "file", Path.GetFileName(file.FileName));
        return ReadAsync<FileCard>(HttpMethod.Post, scope == null ? "knowledge" : "files", actor, form, ct);
    }

    internal async Task<IActionResult> StreamAsync(HttpContext context, string route, Guid actor, bool preview,
        CancellationToken ct)
    {
        var deadline = Deadline(ct);
        context.Response.RegisterForDispose(deadline);
        HttpResponseMessage response;
        Stream content;
        try
        {
            response = await SendAsync(HttpMethod.Get, route, actor, null, deadline.Token);
            context.Response.RegisterForDispose(response);
            content = await response.Content.ReadAsStreamAsync(deadline.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new PeerException(504); }
        catch (Exception ex) when (ex is HttpRequestException or IOException) { throw new PeerException(503); }
        var media = response.Content.Headers.ContentType?.MediaType;
        var inline = preview && media == "text/plain";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
        context.Response.Headers.CacheControl = "private, no-store";
        var disposition = response.Content.Headers.ContentDisposition;
        var filename = Path.GetFileName((disposition?.FileNameStar ?? disposition?.FileName)?.Trim('"'));
        return new FileStreamResult(new DownloadStream(content, deadline.Token), inline ? media! : "application/octet-stream")
        {
            FileDownloadName = inline ? null : string.IsNullOrWhiteSpace(filename) ? "download" : filename
        };
    }
}

// MVC reads after the controller returns. ResponseHeadersRead alone does not bound that part of the transfer.
internal sealed class DownloadStream(Stream content, CancellationToken deadline) : Stream
{
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline);
        try { return await content.ReadAsync(buffer, timeout.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            // PublicApiMiddleware sends 504 before the first byte or aborts an already started response.
            throw new BadHttpRequestException("File download timed out.", StatusCodes.Status504GatewayTimeout);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) content.Dispose();
        base.Dispose(disposing);
    }
}
