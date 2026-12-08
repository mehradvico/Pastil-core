using Application.Services.ProviderSrvs.VenueHistorySrv.Iface;
using Application.Services.ProviderSrvs.VenueHistorySrv;
using Application.Services.ProviderSrvs.VenueHistorySrv.Dto;
using Api.Authorization;
using Application.Common.Dto.Result;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers;

[Area("Admin")]
[Route("api/[area]/[controller]")]
[ApiController]
[Authorize(Policy = PolicyNames.AdminOnly)]
public sealed class VenueChangeHistoryController(IVenueChangeHistoryService history) : ControllerBase
{
    [HttpGet("{kind}/{id:long}")]
    [ProducesResponseType(typeof(BaseResultDto<VenueChangeHistoryPage>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(string kind, long id, [FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        kind = kind.ToLowerInvariant();
        if (!VenueHistoryFormat.VenueKinds.Contains(kind) || id <= 0 || pageIndex < 1 || pageSize is < 1 or > 100 || pageIndex > 1_000_000)
            return BadRequest(new BaseResultDto(false, "پارامترهای سابقه تغییرات معتبر نیست."));

        var page = await history.GetAsync(kind, id, pageIndex, pageSize, cancellationToken);
        return page == null
            ? NotFound(new BaseResultDto(false, Resource.Notification.NothingFound))
            : Ok(new BaseResultDto<VenueChangeHistoryPage>(true, page));
    }
}
