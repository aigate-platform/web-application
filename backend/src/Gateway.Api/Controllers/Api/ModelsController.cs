using Gateway.Api.Auth;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Controllers.Api;

public sealed record PublicModel(Guid ModelId, string Provider, string DeploymentType, string DisplayName,
    bool Available, int ContextWindow, int MaxInputTokens, decimal PriceRubPerToken);
public sealed record ModelList(PublicModel[] Items, bool AutoAvailable);

[ApiController]
[Route("api/v1/models")]
public sealed class ModelsController(GatewayDbContext db, CurrentUser user) : ControllerBase
{
    [HttpGet]
    public async Task<ModelList> List(CancellationToken ct)
    {
        var items = await db.Models.Where(m => m.Enabled).OrderBy(m => m.DisplayName).ThenBy(m => m.Id)
            .Select(m => new PublicModel(m.Id, m.Provider, m.DeploymentType, m.DisplayName, m.Available,
                m.ContextWindow, m.MaxInputTokens, m.PriceRubPerToken)).ToArrayAsync(ct);
        var candidates = items.Where(m => m.Available).Select(m => m.ModelId).ToArray();
        var now = await db.NowAsync(ct);
        var auto = await db.QuotaLimits.AnyAsync(q => q.UserId == user.UserId && candidates.Contains(q.ModelId) &&
            q.HourLimit > 0 && q.DayLimit > 0 && q.WeekLimit > 0 &&
            !db.QuotaBuckets.Any(b => b.UserId == q.UserId && b.ModelId == q.ModelId &&
                b.StartsAt <= now && now < b.EndsAt && (decimal)b.UsedTokens + b.ReservedTokens >=
                    (b.Period == "hour" ? q.HourLimit : b.Period == "day" ? q.DayLimit : q.WeekLimit)), ct);
        return new(items, auto);
    }
}
