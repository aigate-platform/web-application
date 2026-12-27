using System.Text.Json;
using Gateway.Api.Contracts;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;
using static Gateway.Api.Services.Settings.CatalogPolicy;

namespace Gateway.Api.Services.Settings;

public sealed class ModelCatalogService(IDbContextFactory<GatewayDbContext> factory, ProviderKeys keys,
    IConfiguration config)
{
    internal async Task<JournalPage<ModelAdmin>> ListAsync(Guid? cursor, int limit, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var query = db.Models.AsNoTracking();
        if (cursor is Guid id)
        {
            if (!await query.AnyAsync(m => m.Id == id, ct)) throw Invalid();
            query = query.Where(m => m.Id.CompareTo(id) > 0);
        }
        var rows = await query.OrderBy(m => m.Id).Take(limit + 1).ToArrayAsync(ct);
        return new(rows.Take(limit).Select(ModelAdmin.From).ToArray(), rows.Length > limit ? rows[limit - 1].Id : null);
    }

    internal async Task<ModelAdmin?> FindAsync(Guid id, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var model = await db.Models.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, ct);
        return model == null ? null : ModelAdmin.From(model);
    }

    internal async Task<ModelConnection?> ConnectionAsync(Guid id, (Guid Request, Guid Execution)? job, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        GenerationRequest? request = null;
        if (job is { } generation)
            request = (await ExecutionService.BeforeDispatchAsync(db, generation.Request, generation.Execution, ct)).Request;
        else
            await db.LockAccessAsync(ct); // Routing probe, including enabled models awaiting the first observation.

        var m = await db.Models.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id && m.Enabled, ct);
        if (m == null) return null;
        if (request != null)
        {
            if (request.ProcessingConfig == null) throw new GenerationConflictException();
            using var snapshot = JsonDocument.Parse(request.ProcessingConfig);
            var version = snapshot.RootElement.GetProperty("ConfigVersion").GetInt64();
            if (!m.Available || !ExecutionService.MatchesSnapshot(snapshot.RootElement, id, m.ConfigVersion) ||
                !await db.GatewaySettings.AnyAsync(s => s.ConfigVersion == version, ct))
                throw new ConfigurationChangedException();
        }
        ValidateProfile(m, ProviderPolicy.Load(config));
        var connection = new ModelConnection(m, m.ApiKeyCiphertext == null ? null : keys.Open(m));
        await tx.CommitAsync(ct);
        return connection;
    }

    internal async Task<ModelAdmin> CreateAsync(Guid actor, JsonElement input, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var label = await RequireAdminAsync(db, actor, ct);
        var m = new Model { Id = Guid.NewGuid(), Provider = input.ValueKind == JsonValueKind.Object ?
            input.Text("provider", 128) : throw Invalid(), DeploymentType = input.Text("deployment_type"),
            ProviderModelId = "", DisplayName = "", BaseUrl = "", TokenizerProfile = "" };
        Apply(m, input, true);
        db.Models.Add(m);
        await AuditAsync(db, actor, label, "model.create", m.Id.ToString(), ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ModelAdmin.From(m);
    }

    internal async Task<ModelAdmin?> UpdateAsync(Guid actor, Guid id, JsonElement input, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var label = await RequireAdminAsync(db, actor, ct);
        var model = await db.Models.SingleOrDefaultAsync(m => m.Id == id, ct);
        if (model == null) return null;
        Apply(model, input, false);
        if (db.ChangeTracker.HasChanges())
        {
            model.Available = false;
            model.AvailabilityCheckedAt = null;
        }
        await AuditAsync(db, actor, label, "model.update", id.ToString(), ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ModelAdmin.From(model);
    }

    private void Apply(Model m, JsonElement input, bool create)
    {
        string[] fields = ["provider_model_id", "display_name", "tokenizer_profile", "base_url", "enabled",
            "context_window", "max_input_tokens", "max_output_tokens", "price_rub_per_token",
            "generation_parameters", "api_key"];
        Fields(input, false, create ? [.. fields, "provider", "deployment_type"] : fields);
        bool Set(string name) => create || input.TryGetProperty(name, out _);
        if (Set("provider_model_id")) m.ProviderModelId = input.Text("provider_model_id");
        if (Set("display_name")) m.DisplayName = input.Text("display_name", 256);
        if (Set("tokenizer_profile")) m.TokenizerProfile = input.Text("tokenizer_profile", 128);
        if (Set("enabled")) m.Enabled = input.Boolean("enabled");
        if (Set("context_window")) m.ContextWindow = input.Positive("context_window");
        if (Set("max_input_tokens")) m.MaxInputTokens = input.Positive("max_input_tokens");
        if (Set("max_output_tokens")) m.MaxOutputTokens = input.Positive("max_output_tokens");
        if (Set("price_rub_per_token"))
        {
            if (!input.TryGetProperty("price_rub_per_token", out var json)) throw Invalid();
            var price = Number(json, 1000000);
            if (decimal.Round(price, 8) != price || !JsonElement.DeepEquals(json, JsonSerializer.SerializeToElement(price)))
                throw Invalid();
            m.PriceRubPerToken = price;
        }
        if (Set("generation_parameters"))
        {
            if (!input.TryGetProperty("generation_parameters", out var options)) throw Invalid();
            m.GenerationParameters = options.GetRawText();
        }
        var previous = m.BaseUrl;
        if (Set("base_url")) m.BaseUrl = input.Text("base_url");
        if (input.TryGetProperty("api_key", out _)) keys.Set(m, input.Text("api_key"));
        else if (previous != m.BaseUrl && m.ApiKeyCiphertext != null) throw Invalid();
        // An operator may always take an obsolete profile out of service.
        if (create || m.Enabled || input.EnumerateObject().Any(f => f.Name != "enabled"))
            ValidateProfile(m, ProviderPolicy.Load(config));
    }

    internal async Task<bool> ObserveAsync(Guid id, long version, bool available, DateTime checkedAt, CancellationToken ct)
    {
        if (checkedAt.Kind != DateTimeKind.Utc) throw Invalid();
        // Compare at PostgreSQL timestamptz precision. Replayed .NET ticks must not supersede the stored observation.
        checkedAt = checkedAt.AddTicks(-(checkedAt.Ticks % TimeSpan.TicksPerMicrosecond));
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        var m = await db.Models.SingleOrDefaultAsync(x => x.Id == id && x.Enabled && x.ConfigVersion == version, ct);
        if (m == null || m.AvailabilityCheckedAt >= checkedAt || checkedAt > await db.NowAsync(ct)) return false;
        if (available) ValidateProfile(m, ProviderPolicy.Load(config));
        m.Available = available;
        m.AvailabilityCheckedAt = checkedAt;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
