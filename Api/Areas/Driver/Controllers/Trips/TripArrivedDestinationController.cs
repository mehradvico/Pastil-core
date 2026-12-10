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
    /// <summary>
    /// اعلام رسیدن راننده به مقصد (پت‌رسان). برای سفر رفت‌وبرگشت، این عمل مسیر برگشت را
    /// با مبدأ و مقصد جابه‌جاشده شروع می‌کند. در سفر رفت‌وبرگشت مرکز، رسیدن اول
    /// تحویل به مرکز و شروع انتظار را هم ثبت می‌کند.
    /// </summary>
    [Area("Driver")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class TripArrivedDestinationController : ControllerBase
    {
        private readonly ITripService _tripService;
        private readonly ICurrentUserHelper _currentUser;
        public TripArrivedDestinationController(ITripService tripService, ICurrentUserHelper currentUser)
        {
            _tripService = tripService;
            _currentUser = currentUser;
        }

        /// <summary>
        /// «به مقصد رسیدم». ثبت گزارش راننده برای رسیدن به مقصد نهایی الزامی است.
        /// </summary>
        [HttpPut("{id}")]
        [ProducesResponseType(typeof(BaseResultDto<TripVDto>), 200)]
        public async Task<IActionResult> Put(long id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] TripDriverCompletionDto completion = null)
        {
            var result = await _tripService.AdvanceTripProgressAsync(id, _currentUser.CurrentUser.DriverId, TripProgressStageEnum.ArrivedDestination, completion);
            return Ok(result);
        }
    }
}
