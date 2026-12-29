using System.IO.Pipelines;
using Gateway.Api.Controllers.Api;
using Gateway.Api.Services;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class FileTransportTests
{
    [Fact]
    public void UploadChecksProjectAndAnyReturnedChat()
    {
        var target = new FileScope("project", Guid.NewGuid(), Guid.NewGuid());
        FilesController.ValidateUploadScope(target, target);
        FilesController.ValidateUploadScope(target, target with { ChatId = null });
        FilesController.ValidateUploadScope(null, new FileScope("knowledge"));
        foreach (var other in new[] {
            target with { ProjectId = Guid.NewGuid() }, target with { ChatId = Guid.NewGuid() },
            new FileScope("personal", target.ChatId), new FileScope("knowledge") })
            Assert.Equal(503, Assert.Throws<PeerException>(() => FilesController.ValidateUploadScope(target, other)).Status);
        Assert.Throws<PeerException>(() => FilesController.ValidateUploadScope(
            new FileScope("personal", target.ChatId), new FileScope("personal")));
    }

    [Fact]
    public async Task DownloadStopsIfFileStallsAfterHeaders()
    {
        Assert.Equal(TimeSpan.FromSeconds(10), ServiceClient.Budget("internal_http"));
        Assert.Equal(TimeSpan.FromSeconds(120), ServiceClient.Budget("upload"));
        using var deadline = new CancellationTokenSource();
        var pipe = new Pipe();
        await using var stream = new DownloadStream(pipe.Reader.AsStream(), deadline.Token);
        var pending = stream.ReadAsync(new byte[8].AsMemory()).AsTask();
        deadline.Cancel();
        var error = await Assert.ThrowsAsync<BadHttpRequestException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(504, error.StatusCode);
        await pipe.Writer.CompleteAsync();
    }

    [Fact]
    public async Task DownloadPreservesFileBytesAndClientCancellation()
    {
        using var deadline = new CancellationTokenSource();
        var bytes = "sample"u8.ToArray();
        await using var stream = new DownloadStream(new MemoryStream(bytes), deadline.Token);
        using var output = new MemoryStream();
        await stream.CopyToAsync(output);
        Assert.Equal(bytes, output.ToArray());
        var cancel = new CancellationToken(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stream.ReadAsync(new byte[1], 0, 1, cancel));
    }
}
