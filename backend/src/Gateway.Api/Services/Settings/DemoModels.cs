using System.Text.Json;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Settings;

internal static class DemoModels
{
    internal static readonly Guid Local = Guid.Parse("da710000-0000-4000-8000-000000000001");
    internal static readonly Guid External = Guid.Parse("da710000-0000-4000-8000-000000000002");

    internal static async Task SeedAsync(GatewayDbContext db, ProviderKeys keys, Guid[] users, CancellationToken ct)
    {
        if (users.Length == 0 || users.Distinct().Count() != users.Length)
            throw new InvalidOperationException("Set Demo:UserIds to distinct test account IDs.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LockAccessAsync(ct);
        if (await db.Users.CountAsync(u => users.Contains(u.Id) && u.DeletedAt == null, ct) != users.Length)
            throw new InvalidOperationException("Demo account not found.");
        await new SettingsInitializer(db).InitializeAsync(ct);
        var profile = SettingsInitializer.Profile.GetProperty("local_llm");
        foreach (var id in new[] { Local, External })
        {
            var local = id == Local;
            var model = await db.Models.SingleOrDefaultAsync(m => m.Id == id, ct);
            if (model == null)
            {
                var window = local ? profile.GetProperty("context_tokens").GetInt32() : 16384;
                var output = local ? profile.GetProperty("max_output_tokens").GetInt32() : 1024;
                model = new Model { Id = id, Provider = "Q1 demo", DeploymentType = local ? "local" : "external",
                    DisplayName = local ? "Demo Local" : "Demo External", ProviderModelId = local ?
                        profile.GetProperty("model").GetString()! : "demo-external",
                    BaseUrl = local ? "https://local.invalid:8080/v1" : "https://external.invalid/v1",
                    TokenizerProfile = "demo", Available = true, ContextWindow = window,
                    MaxInputTokens = window - output, MaxOutputTokens = output,
                    PriceRubPerToken = local ? 0.00001m : 0.00005m };
                if (!local) keys.Set(model, "synthetic-only");
                db.Models.Add(model);
            }
            else if (model.Provider != "Q1 demo") throw new InvalidOperationException("Demo ID already occupied.");
            var existing = await db.QuotaLimits.Where(l => l.ModelId == id && users.Contains(l.UserId))
                .Select(l => l.UserId).ToArrayAsync(ct);
            foreach (var user in users.Except(existing))
                db.QuotaLimits.Add(new QuotaLimit { UserId = user, ModelId = id,
                    HourLimit = 20000, DayLimit = 100000, WeekLimit = 500000 });
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
