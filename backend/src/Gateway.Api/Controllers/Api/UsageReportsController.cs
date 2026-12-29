using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers.Api;

[ApiController]
[Route("api/v1")]
public sealed class UsageReportsController(UsageService usage) : ControllerBase
{
    [HttpGet("me/usage")]
    [Authorize]
    public Task<UsageReport> GetMyUsage([FromQuery] UsageQuery query, CancellationToken ct)
    {
        ValidateFilters();
        if (Request.Query.ContainsKey("user_id"))
            throw new BadHttpRequestException("Personal reports cannot specify an account.");
        return usage.PersonalAsync(query, ct);
    }

    [HttpGet("admin/usage")]
    [Authorize(Roles = "administrator")]
    public Task<UsageReport> GetOrgUsage([FromQuery] UsageQuery query,
        [FromQuery(Name = "user_id")] Guid? userId, CancellationToken ct)
    {
        ValidateFilters();
        return usage.OrganizationAsync(query, userId, ct);
    }

    // An empty or repeated user_id must never silently select the entire organization.
    private void ValidateFilters()
    {
        if (Request.Query.Any(p => p.Key is not ("from" or "to" or "group_by" or "model_id" or "user_id" or "limit" or "cursor")
            || p.Value.Count != 1 || string.IsNullOrWhiteSpace(p.Value[0])))
            throw new BadHttpRequestException("Invalid usage filters.");
    }
}
