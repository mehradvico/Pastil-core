using Application.Common.Interface;
using Application.Common.Dto.Result;
using Application.Services.ReservationTransferSrv;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers;

[Area("Admin"), Route("api/[area]/[controller]"), ApiController, Authorize(Policy = global::Api.Authorization.PolicyNames.AdminOnly)]
public class ReservationTransferController(ReservationTransferService service, ICurrentUserHelper current, IDataBaseContext db) : ControllerBase
{
    [HttpGet("{kind}/{id:long}/History")]
    public async Task<IActionResult> History(string kind, long id, CancellationToken ct)
    {
        if (kind is not ("groomer" or "clinic" or "coach" or "school" or "pansion") || id <= 0)
            return BadRequest(new BaseResultDto(false, Resource.Notification.InvalidData));
        var entries = await db.ReservationTransfers.AsNoTracking().Where(x => x.Kind == kind && x.ReserveId == id)
            .OrderByDescending(x => x.Id)
            .Select(x => new { x.Id, x.AdminId, x.CreatedAt, x.Reason, x.FromVenueId, x.ToVenueId,
                x.SourceJson, x.DestinationJson, x.PreviewJson }).ToListAsync(ct);
        return Ok(new BaseResultDto<object>(true, entries));
    }

    [HttpGet("{kind}/{id:long}/Candidates")]
    public async Task<IActionResult> Candidates(string kind, long id, DateTime? start, DateTime? end, CancellationToken ct) =>
        Ok(await service.CandidatesAsync(kind, id, start, end, ct));

    [HttpPost("{kind}/{id:long}/Preview")]
    public async Task<IActionResult> Preview(string kind, long id, ReservationTransferInput dto, CancellationToken ct) =>
        Ok(await service.PreviewAsync(kind, id, dto, ct));

    [HttpPost("{kind}/{id:long}/Commit")]
    public async Task<IActionResult> Commit(string kind, long id, ReservationTransferInput dto, CancellationToken ct) =>
        Ok(await service.CommitAsync(kind, id, dto, current.CurrentUser.UserId, ct));
}
