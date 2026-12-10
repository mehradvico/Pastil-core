using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Services.TripSrv.TripSrv.Dto;
using Application.Services.TripSrv.TripSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Api.Areas.Driver.Controllers
{
    /// <summary>ثبت تحویل‌های پت در سفر رفت‌وبرگشت متصل به رزرو مرکز.</summary>
    [Area("Driver")]
    [Route("api/[area]/[controller]/{id:long}")]
    [ApiController]
    [Authorize]
    [ProducesResponseType(typeof(BaseResultDto<TripVDto>), 200)]
    public class TripVenueHandoffController(ITripService tripService, ICurrentUserHelper currentUser) : ControllerBase
    {
        /// <summary>تحویل پت به مرکز و شروع محاسبهٔ انتظار.</summary>
        [HttpPut("DropOff")]
        public async Task<IActionResult> DropOff(long id) => Ok(await tripService.AdvanceVenueHandoffAsync(
            id, currentUser.CurrentUser.DriverId, TripVenueHandoffAction.DropOff));

        /// <summary>تحویل گرفتن پت از مرکز و قطعی شدن هزینهٔ انتظار.</summary>
        [HttpPut("PickUp")]
        public async Task<IActionResult> PickUp(long id) => Ok(await tripService.AdvanceVenueHandoffAsync(
            id, currentUser.CurrentUser.DriverId, TripVenueHandoffAction.PickUp));

        /// <summary>تحویل پت به مشتری و تکمیل سفر همراه گزارش راننده.</summary>
        [HttpPut("DeliverToCustomer")]
        public async Task<IActionResult> DeliverToCustomer(long id,
            [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] TripDriverCompletionDto completion = null)
            => Ok(await tripService.AdvanceVenueHandoffAsync(id, currentUser.CurrentUser.DriverId,
                TripVenueHandoffAction.DeliverToCustomer, completion));
    }
}
