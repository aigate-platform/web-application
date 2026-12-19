using System.Security.Cryptography;
using System.Text.Json;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Generation;

internal sealed record CheckData(string CheckId, Guid ModelId, string Status, string? PayloadSha256 = null,
    JsonElement? PreparedPayload = null, long ReplacementCount = 0, string[]? RuleIds = null,
    Dictionary<string, long>? EntityCounts = null, string? ErrorCode = null, string? MaskingId = null);

internal sealed record StoredCheck(bool Inserted, Guid? NewIncidentId);

internal sealed class DlpCheckStore(RequestFingerprint fingerprints, PayloadCipher cipher)
{
    // The caller owns the transaction for the check, protected payload, incident and inbox entries.
    internal async Task<StoredCheck> StoreAsync(GatewayDbContext db, Guid id, Guid execution, CheckData data,
        CancellationToken ct)
    {
        Validate(data);
        var (request, receipt) = await ExecutionService.CurrentAsync(db, id, execution, ct);
        if (request.SelectedModelId is { } selected && selected != data.ModelId)
            throw new GenerationConflictException();

        var rules = (data.RuleIds ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var counts = new SortedDictionary<string, long>(data.EntityCounts ?? [], StringComparer.Ordinal);
        // Routing hashes the exact provider bytes. Re-serializing JSON here need not yield the same byte stream.
        var fingerprint = fingerprints.Hash("dlp-check-v1", new { id, data.CheckId, data.ModelId, data.Status,
            data.PayloadSha256, data.PreparedPayload, data.ReplacementCount, rules, counts, data.ErrorCode });
        // Only the keyed fingerprint includes the temporary masking identifier.
        if (data.MaskingId != null)
            fingerprint = fingerprints.Hash("dlp-mask-v1", new { fingerprint, data.MaskingId });
        var prior = await db.DlpChecks.AsNoTracking().SingleOrDefaultAsync(
            d => d.RequestId == id && d.CheckId == data.CheckId, ct);
        if (prior != null)
        {
            if (!CryptographicOperations.FixedTimeEquals(prior.EventFingerprint, fingerprint))
                throw new GenerationConflictException();
            return new(false, null);
        }
        if (request.DispatchId.HasValue || !await db.Models.AnyAsync(m => m.Id == data.ModelId, ct))
            throw new GenerationConflictException();

        var ttl = await db.GatewaySettings.Select(s => new { s.ContextRetentionSeconds, s.IncidentRetentionSeconds })
            .SingleAsync(ct);
        var now = await db.NowAsync(ct);
        var payload = data.PreparedPayload is { } body
            ? cipher.Encrypt(id, data.CheckId, data.PayloadSha256!, body, now.AddSeconds(ttl.ContextRetentionSeconds))
            : null;
        db.DlpChecks.Add(new DlpCheck { RequestId = id, CheckId = data.CheckId, ModelId = data.ModelId,
            Status = data.Status, PayloadSha256 = data.PayloadSha256, ReplacementCount = data.ReplacementCount,
            TriggeredRuleIds = rules, EntityCounts = JsonSerializer.Serialize(counts), ErrorCode = data.ErrorCode,
            EventFingerprint = fingerprint, CreatedAt = now });
        if (payload != null) db.RequestPayloads.Add(payload);

        Guid? incidentId = null;
        var failed = data.Status == "failed";
        if (failed || data.ReplacementCount > 0)
        {
            var incident = failed ? null : await db.Incidents.SingleOrDefaultAsync(i =>
                i.RequestId == id && i.Kind == "dlp_detection", ct);
            if (incident == null)
            {
                incidentId = Guid.NewGuid();
                incident = new Incident { Id = incidentId.Value, RequestId = id, ActorId = receipt.ActorId,
                    Kind = failed ? "technical_error" : "dlp_detection", EventKey = failed ? data.CheckId : "detection",
                    ErrorCode = data.ErrorCode, CreatedAt = now, ExpiresAt = now.AddSeconds(ttl.IncidentRetentionSeconds) };
                db.Incidents.Add(incident);
            }
            incident.ModelId = data.ModelId;
            incident.ReplacementCount = checked(incident.ReplacementCount + data.ReplacementCount);
            incident.RuleIds = incident.RuleIds.Union(rules, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        }
        if (incidentId.HasValue)
        {
            // The request lock serializes new checks. A repeated detection reuses the first inbox entries.
            var recipients = await db.Users.Where(u => u.DeletedAt == null && u.BlockedAt == null &&
                    (u.Role == "administrator" || u.Role == "moderator"))
                .Select(u => u.Id).ToArrayAsync(ct);
            foreach (var recipient in recipients)
                db.Notifications.Add(new Notification { RecipientId = recipient, IncidentId = incidentId,
                    Kind = failed ? "dlp_error" : "dlp_masking", CreatedAt = now });
        }
        if (await db.NowAsync(ct) >= request.DeadlineAt) throw new GenerationConflictException();
        await db.SaveChangesAsync(ct);
        return new(true, incidentId);
    }

    private static void Validate(CheckData data)
    {
        if (string.IsNullOrWhiteSpace(data.CheckId) || data.ModelId == Guid.Empty ||
            data.ReplacementCount < 0 || data.RuleIds?.Any(string.IsNullOrWhiteSpace) == true ||
            data.EntityCounts?.Any(p => string.IsNullOrWhiteSpace(p.Key) || p.Value < 0) == true)
            throw new ArgumentException("Invalid check metadata.");
        if (data.Status == "done" && data.PreparedPayload.HasValue && data.ErrorCode == null &&
            data.PayloadSha256 is { Length: 64 } hash && hash.All(char.IsAsciiHexDigitLower)) return;
        if (data.Status == "failed" && data.PreparedPayload == null && data.PayloadSha256 == null &&
            data.ReplacementCount == 0 && data.RuleIds is null or [] && data.EntityCounts is null or { Count: 0 } &&
            data.ErrorCode is { Length: > 0 and <= 96 } code && code.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            return;
        throw new ArgumentException("Invalid check result.");
    }
}
