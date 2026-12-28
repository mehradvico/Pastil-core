using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.TripSrv.TripSrv.Dto;
using Application.Services.TripSrv.TripSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.EndUser.Controllers
{
    /// <summary>ثبت امتیاز و بازخورد کاربر برای سفر پت‌رسان تکمیل‌شده.</summary>
    [Area("EndUser")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class TripReviewController(ITripService tripService, ICurrentUserHelper currentUser) : ControllerBase
    {
        [HttpGet("Pending")]
        [ProducesResponseType(typeof(BaseResultDto<long?>), 200)]
        public async Task<IActionResult> GetPending() =>
            Ok(await tripService.GetPendingReviewTripIdAsync(currentUser.CurrentUser.UserId));

        [HttpPost("Prompt")]
        public async Task<IActionResult> Prompt([FromQuery] long? tripId) =>
            Ok(await tripService.ClaimReviewPromptAsync(currentUser.CurrentUser.UserId, tripId));

        [HttpPut("{id:long}")]
        [ProducesResponseType(typeof(BaseResultDto<TripReviewDto>), 200)]
        public async Task<IActionResult> Put(long id, TripReviewDto dto) =>
            Ok(await tripService.ReviewAsync(id, currentUser.CurrentUser.UserId, dto));
    }
}
