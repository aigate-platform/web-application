using System.Text.Json;
using System.Text.Json.Serialization;
using Gateway.Api.Contracts;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Generation;

public sealed record Claim(Guid RequestId, Guid ExecutionId, DateTime DeadlineAt);
public sealed record Dispatch(Guid DispatchId, DateTime AuthorizedAt);
public sealed record DispatchInput(Guid ModelId, Guid ReservationId, string CheckId, string PayloadSha256,
    SourceRef[] Sources, long SettingsVersion, long ModelConfigVersion);
public sealed record Scope(string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ChatId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ProjectId = null);
public sealed record SourceRef(string Kind, Guid SourceId, string Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ChatId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ProjectId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? Locator = null);
public sealed record HistoryMessage(Guid Id, string Role, string Text, SourceRef Source,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AuthorId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AuthorLabel);
public sealed record ContextModel(Guid ModelId, string Provider, string DeploymentType, string ProviderModelId,
    string TokenizerProfile, bool Enabled, bool Available, int ContextWindow, int MaxInputTokens, int MaxOutputTokens,
    JsonElement GenerationParameters, decimal PriceRubPerToken, long ModelConfigVersion);
public sealed record RequestContext(Guid RequestId, Guid ActorId, Guid ChatId, DateTime AcceptedAt, DateTime DeadlineAt,
    Scope Scope, HistoryMessage Question, HistoryMessage[] History, Guid[] FileIds, Guid[] SkillIds,
    string ModelSelection, ContextModel[] Models, string SystemPrompt, JsonElement Compression, string CavemanMode,
    long SettingsVersion);

public sealed class ExecutionService(IDbContextFactory<GatewayDbContext> factory)
{
    public async Task<Claim> ClaimAsync(Guid id, string worker, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var (job, receipt) = await db.LockRequestAsync(id, ct) ?? throw new GenerationConflictException();
        var now = await db.NowAsync(ct);
        if (job.Status != "queued" || job.ExecutionId != null || job.DeadlineAt <= now ||
            string.IsNullOrWhiteSpace(worker)) throw new GenerationConflictException();
        job.Status = receipt.Status = "processing";
        job.Stage = "preparing";
        job.ExecutionId = Guid.NewGuid();
        job.WorkerId = worker;
        job.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(id, job.ExecutionId.Value, job.DeadlineAt);
    }

    internal static async Task<LockedRequest> CurrentAsync(GatewayDbContext db, Guid id, Guid execution, CancellationToken ct)
    {
        var locked = await db.LockRequestAsync(id, ct) ?? throw new GenerationConflictException();
        var job = locked.Request;
        if (job.Status != "processing" || job.ExecutionId != execution || job.DeadlineAt <= await db.NowAsync(ct))
            throw new GenerationConflictException();
        return locked;
    }

    public async Task StageAsync(Guid id, Guid execution, string stage, PublicNotice[]? warnings, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var job = (await CurrentAsync(db, id, execution, ct)).Request;
        string[] stages = ["preparing","extracting","retrieving","compressing","masking","checking_quota","generating","restoring"];
        var next = Array.IndexOf(stages, stage);
        if (next < 0 || (next >= 6) != job.DispatchId.HasValue ||
            next < Array.IndexOf(stages, job.Stage) && stage != "masking")
            throw new GenerationConflictException();
        job.Stage = stage;
        if (warnings != null) job.Warnings = JsonSerializer.Serialize(warnings, JsonSerializerOptions.Web);
        job.UpdatedAt = await db.NowAsync(ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    internal static async Task<LockedRequest> BeforeDispatchAsync(GatewayDbContext db, Guid id, Guid execution, CancellationToken ct)
    {
        await db.LockAccessAsync(ct);
        var ids = await (from job in db.Requests join receipt in db.RequestAccounting on job.Id equals receipt.RequestId
                         where job.Id == id select new { job.ChatId, receipt.ActorId }).SingleOrDefaultAsync(ct);
        if (ids is null || await ChatAccessService.ResolveAsync(db, ids.ActorId, ids.ChatId, ct) is not { CanWrite: true })
            throw new AccessDeniedException();
        var locked = await CurrentAsync(db, id, execution, ct);
        if (locked.Request.DispatchId.HasValue) throw new GenerationConflictException();
        return locked;
    }

    internal static async Task<ContextModel[]> ReadModelsAsync(IQueryable<Model> query, CancellationToken ct)
    {
        var rows = await query.OrderBy(m => m.Id)
            .Select(m => new { ModelId = m.Id, m.Provider, m.DeploymentType, m.ProviderModelId, m.TokenizerProfile,
                m.Enabled, m.Available, m.ContextWindow, m.MaxInputTokens, m.MaxOutputTokens, m.GenerationParameters,
                m.PriceRubPerToken, ModelConfigVersion = m.ConfigVersion }).ToArrayAsync(ct);
        return rows.Select(m => new ContextModel(m.ModelId, m.Provider, m.DeploymentType, m.ProviderModelId, m.TokenizerProfile,
            m.Enabled, m.Available, m.ContextWindow, m.MaxInputTokens, m.MaxOutputTokens,
            JsonSerializer.Deserialize<JsonElement>(m.GenerationParameters),
            m.PriceRubPerToken, m.ModelConfigVersion)).ToArray();
    }

    internal static bool MatchesSnapshot(JsonElement config, Guid modelId, long version) =>
        config.GetProperty("Models").EnumerateArray().Any(m => m.GetProperty("ModelId").GetGuid() == modelId &&
            m.GetProperty("ModelConfigVersion").GetInt64() == version);

    public async Task<RequestContext> ContextAsync(Guid id, Guid execution, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var (job, receipt) = await BeforeDispatchAsync(db, id, execution, ct);
        var project = await db.Chats.Where(c => c.Id == job.ChatId).Select(c => c.ProjectId).SingleAsync(ct);
        var settings = await db.GatewaySettings.AsNoTracking().SingleAsync(ct);
        var models = await ReadModelsAsync(db.Models.Where(m => m.Enabled && m.Available &&
            (job.SelectedModelId == null || m.Id == job.SelectedModelId)), ct);
        // Pin versions only. No prompts, message bodies, URLs or API keys in the snapshot.
        var versions = JsonSerializer.Serialize(new { settings.ConfigVersion,
            Models = models.Select(m => new { m.ModelId, m.ModelConfigVersion }) });
        if (job.ProcessingConfig != null && !JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(versions),
                JsonSerializer.Deserialize<JsonElement>(job.ProcessingConfig))) throw new ConfigurationChangedException();
        job.ProcessingConfig = versions;
        var messages = await db.Messages.AsNoTracking().Where(m => m.ChatId == job.ChatId)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).ToArrayAsync(ct);
        HistoryMessage Map(Message m) => new(m.Id, m.Role, m.Text,
            new("message", m.Id, m.Version, m.ChatId, project), m.AuthorId, m.AuthorLabel);
        var files = await db.RequestFiles.Where(f => f.RequestId == id).OrderBy(f => f.Ordinal)
            .Select(f => f.FileId).ToArrayAsync(ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(id, receipt.ActorId, job.ChatId, receipt.AcceptedAt, job.DeadlineAt,
            new(project.HasValue ? "project" : "personal", job.ChatId, project),
            Map(messages.Single(m => m.RequestId == id && m.Role == "user")),
            messages.Where(m => m.RequestId != id).Select(Map).ToArray(), files, job.SelectedSkillIds,
            job.SelectedModelId?.ToString() ?? "auto", models, settings.SystemPrompt,
            JsonSerializer.Deserialize<JsonElement>(settings.Compression), settings.CavemanMode, settings.ConfigVersion);
    }

    public async Task<Dispatch> DispatchAsync(Guid id, Guid execution, DispatchInput input, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (input.Sources == null || input.Sources.Any(s => s == null))
            throw new BadHttpRequestException("Invalid dispatch sources.");
        var (job, receipt) = await BeforeDispatchAsync(db, id, execution, ct);
        if (job.ProcessingConfig is null) throw new GenerationConflictException();
        using var snapshot = JsonDocument.Parse(job.ProcessingConfig);
        var config = snapshot.RootElement;
        if (input.SettingsVersion != config.GetProperty("ConfigVersion").GetInt64() ||
            !MatchesSnapshot(config, input.ModelId, input.ModelConfigVersion) ||
            !await db.GatewaySettings.AnyAsync(s => s.ConfigVersion == input.SettingsVersion, ct) ||
            !await db.Models.AnyAsync(m => m.Id == input.ModelId && m.Enabled && m.Available &&
                m.ConfigVersion == input.ModelConfigVersion, ct)) throw new ConfigurationChangedException();
        var hold = await db.QuotaReservations.SingleOrDefaultAsync(r => r.RequestId == id && r.Id == input.ReservationId &&
            r.State == "active" && r.ModelId == input.ModelId, ct) ?? throw new GenerationConflictException();
        if (!await db.DlpChecks.AnyAsync(d => d.RequestId == id && d.ModelId == input.ModelId &&
            d.CheckId == input.CheckId && d.Status == "done" && d.PayloadSha256 == input.PayloadSha256, ct))
            throw new GenerationConflictException();
        var project = await db.Chats.Where(c => c.Id == job.ChatId).Select(c => c.ProjectId).SingleAsync(ct);
        var scope = new Scope(project.HasValue ? "project" : "personal", job.ChatId, project);
        // Routing has checked actual file versions with F07. Recheck local revocations under access_gate.
        if (await db.RequestFiles.AnyAsync(f => f.RequestId == id && db.FileAccessRevocations.Any(r =>
            r.FileId == f.FileId && (r.ChatId == null || r.ChatId == job.ChatId)), ct))
            throw new AccessDeniedException();
        var allowed = await AccessService.SourcesAsync(db, scope, input.Sources, ct, requestId: id);
        if (allowed.Any(a => !a.Allowed)) throw new AccessDeniedException();
        for (var i = 0; i < input.Sources.Length; i++)
        {
            var s = input.Sources[i];
            db.RequestSources.Add(new RequestSource { RequestId = id, Ordinal = i, SourceKind = s.Kind,
                SourceId = s.SourceId, Version = s.Version, ChatId = s.ChatId, ProjectId = s.ProjectId,
                Locator = s.Locator?.GetRawText() });
        }
        await db.LockLimitsAsync(receipt.ActorId, hold.ModelId, hold.ModelId, ct);
        await QuotaService.ItemsAsync(db, hold, receipt.ActorId, receipt.AcceptedAt, ct);
        // Auto can keep the earlier reservation after a failed switch. The aggregate refers
        // to the authorized model, while individual checks and technical errors keep theirs.
        if (job.SelectionMode == "auto")
            await db.Incidents.Where(i => i.RequestId == id && i.Kind == "dlp_detection" && i.ModelId != hold.ModelId)
                .ExecuteUpdateAsync(set => set.SetProperty(i => i.ModelId, hold.ModelId), ct);
        var now = await db.NowAsync(ct);
        if (now >= job.DeadlineAt) throw new GenerationConflictException();
        job.DispatchId = Guid.NewGuid();
        job.DispatchAt = job.UpdatedAt = now;
        job.DispatchCheckId = input.CheckId;
        job.Stage = "generating";
        receipt.ModelId = hold.ModelId;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(job.DispatchId.Value, now);
    }

    public async Task ObserveAsync(Guid id, Guid execution, Guid dispatch, string delivery, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var (job, receipt) = await CurrentAsync(db, id, execution, ct);
        if (dispatch != job.DispatchId || delivery is not ("not_sent" or "attempted_unknown" or "provider_responded") ||
            job.Delivery != null && job.Delivery != delivery) throw new GenerationConflictException();
        job.Delivery = delivery;
        job.UpdatedAt = await db.NowAsync(ct);
        receipt.Attempted = delivery != "not_sent";
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}

public sealed class AccessDeniedException : Exception;
public sealed class ConfigurationChangedException : Exception;
