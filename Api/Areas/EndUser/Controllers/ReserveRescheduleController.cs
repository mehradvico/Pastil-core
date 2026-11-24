using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.ClinicSrvs.ClinicReserveSrv.Iface;
using Application.Services.CoachSrvs.CoachReserveSrv.Iface;
using Application.Services.GroomerSrvs.GroomerReserveSrv.Iface;
using Application.Services.ReserveCompleteSrv;
using Application.Services.ReserveRescheduleSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.EndUser.Controllers;

[Area("EndUser"), Route("api/[area]/[controller]"), ApiController, Authorize]
public class ReserveRescheduleController(ICurrentUserHelper user) : ControllerBase
{
    public record Decision(long ProposalId, bool? Accept);

    [HttpGet("{kind}/{id:long}")]
    [ProducesResponseType(typeof(BaseResultDto<PendingRescheduleDto>), 200)]
    public async Task<IActionResult> Pending(string kind, long id, [FromServices] StaySchoolReserveCompletion stays)
    {
        if (kind is not ("pansion" or "school")) return NotFound();
        return Ok(await stays.GetPendingForBookerAsync(kind, id, user.CurrentUser.UserId));
    }

    [HttpPut("{kind}/{id:long}/decision")]
    [ProducesResponseType(typeof(BaseResultDto), 200)]
    public async Task<IActionResult> Decide(string kind, long id, Decision dto,
        [FromServices] IClinicReserveService clinic, [FromServices] ICoachReserveService coach,
        [FromServices] IGroomerReserveService groomer,
        [FromServices] StaySchoolReserveCompletion stays)
    {
        if (dto?.Accept is not bool accept || dto.ProposalId <= 0)
            return Ok(new BaseResultDto(false, Resource.Notification.InvalidData));
        var booker = user.CurrentUser.UserId;
        BaseResultDto result = kind switch
        {
            "clinic" => await clinic.DecideRescheduleAsync(id, dto.ProposalId, booker, accept),
            "coach" => await coach.DecideRescheduleAsync(id, dto.ProposalId, booker, accept),
            "groomer" => await groomer.DecideRescheduleAsync(id, dto.ProposalId, booker, accept),
            "pansion" or "school" => await stays.DecideRescheduleAsync(kind, id, dto.ProposalId, booker, accept),
            _ => new(false, Resource.Notification.InvalidData)
        };
        return Ok(result);
    }
}
