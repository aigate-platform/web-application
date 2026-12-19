using System.Text.Json;
using System.Text.Json.Serialization;
using Gateway.DataAccess.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Generation;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DlpStatistics([property: JsonRequired] long ReplacementCount, string[] TriggeredRuleIds,
    Dictionary<string, long>? EntityCounts);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DlpEventInput(string CheckId, Guid ModelId, string Status, string? MaskingId,
    DlpStatistics? Statistics, JsonElement? PreparedPayload, string? PayloadSha256, string? ErrorCode);

public interface IDlpEventRecorder
{
    Task RecordAsync(Guid request, Guid execution, DlpEventInput input, CancellationToken ct);
}

internal sealed class DlpEventRecorder(IDbContextFactory<GatewayDbContext> factory, DlpCheckStore checks)
    : IDlpEventRecorder
{
    public async Task RecordAsync(Guid request, Guid execution, DlpEventInput input, CancellationToken ct)
    {
        if (input.Status == "done" && (string.IsNullOrWhiteSpace(input.MaskingId) ||
                input.Statistics?.TriggeredRuleIds == null) ||
            input.Status == "failed" && (input.MaskingId != null || input.Statistics != null))
            throw new BadHttpRequestException("Invalid DLP event.");

        var stats = input.Statistics;
        var data = new CheckData(input.CheckId, input.ModelId, input.Status, input.PayloadSha256,
            input.PreparedPayload, stats?.ReplacementCount ?? 0, stats?.TriggeredRuleIds,
            stats?.EntityCounts, input.ErrorCode, input.MaskingId);
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await checks.StoreAsync(db, request, execution, data, ct);
        }
        catch (ArgumentException)
        {
            throw new BadHttpRequestException("Invalid DLP event.");
        }
        await tx.CommitAsync(ct);
    }
}
