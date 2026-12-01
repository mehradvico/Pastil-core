using Api.Authorization;
using Api.Services.VenueHistory;
using Application.Common.Dto.Result;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System.Text.Json;

namespace Api.Areas.Admin.Controllers;

[Area("Admin")]
[Route("api/[area]/[controller]")]
[ApiController]
[Authorize(Policy = PolicyNames.AdminOnly)]
public sealed class VenueChangeHistoryController(IDataBaseContext db) : ControllerBase
{
    [HttpGet("{kind}/{id:long}")]
    [ProducesResponseType(typeof(BaseResultDto<VenueChangeHistoryPage>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(string kind, long id, [FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        kind = kind.ToLowerInvariant();
        if (!VenueHistorySupport.VenueKinds.Contains(kind) || id <= 0 || pageIndex < 1 || pageSize is < 1 or > 100 || pageIndex > 1_000_000)
            return BadRequest(new BaseResultDto(false, "پارامترهای سابقه تغییرات معتبر نیست."));

        // Ignore soft-delete filters: administrators must still see the history of a deleted venue.
        var venue = kind switch
        {
            "clinic" => await db.Clinics.IgnoreQueryFilters().Where(v => v.Id == id).Select(v => new VenueOwner(v.ProviderId)).FirstOrDefaultAsync(cancellationToken),
            "coach" => await db.Coaches.IgnoreQueryFilters().Where(v => v.Id == id).Select(v => new VenueOwner(v.ProviderId)).FirstOrDefaultAsync(cancellationToken),
            "groomer" => await db.Groomers.IgnoreQueryFilters().Where(v => v.Id == id).Select(v => new VenueOwner(v.ProviderId)).FirstOrDefaultAsync(cancellationToken),
            "pansion" => await db.Pansions.IgnoreQueryFilters().Where(v => v.Id == id).Select(v => new VenueOwner(v.ProviderId)).FirstOrDefaultAsync(cancellationToken),
            "school" => await db.Schools.IgnoreQueryFilters().Where(v => v.Id == id).Select(v => new VenueOwner(v.ProviderId)).FirstOrDefaultAsync(cancellationToken),
            "store" => await db.Stores.IgnoreQueryFilters().Where(v => v.Id == id).Select(v => new VenueOwner(v.ProviderId)).FirstOrDefaultAsync(cancellationToken),
            _ => null
        };
        if (venue == null) return NotFound(new BaseResultDto(false, Resource.Notification.NothingFound));
        var query = db.VenueChangeLogs.AsNoTracking().Where(log => (log.ScopeKind == kind && log.ScopeId == id) ||
            (venue.ProviderId.HasValue && log.ScopeKind == "provider" && log.ScopeId == venue.ProviderId.Value));
        var count = await query.CountAsync(cancellationToken);
        var logs = await query.OrderByDescending(log => log.OccurredAtUtc).ThenByDescending(log => log.Id)
            .Skip((pageIndex - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        var items = logs.Select(log => new VenueChangeHistoryItem(log.Id,
            DateTime.SpecifyKind(log.OccurredAtUtc, DateTimeKind.Utc), log.ActorUserId, log.ActorName,
            log.Action, log.EntityType, log.EntityId,
            JsonSerializer.Deserialize<List<VenueHistoryChange>>(log.ChangesJson, VenueHistorySupport.JsonOptions) ?? new(), log.Source)).ToList();
        return Ok(new BaseResultDto<VenueChangeHistoryPage>(true, new(items, count, pageIndex, pageSize)));
    }

    private sealed record VenueOwner(long? ProviderId);
}

public sealed record VenueChangeHistoryPage(List<VenueChangeHistoryItem> Items, int TotalCount, int PageIndex, int PageSize);
public sealed record VenueChangeHistoryItem(long Id, DateTime OccurredAtUtc, long ActorUserId, string? ActorName,
    string Action, string EntityType, string? EntityId, List<VenueHistoryChange> Changes, string Source);
