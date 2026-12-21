using Application.Common.Dto.Result;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.EndUser.Controllers
{
    /// <summary>
    /// مسیر قبلی ثبت سفر تاریخ‌دار پت‌رسان
    /// </summary>
    [Area("EndUser")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class TripScheduledController : ControllerBase
    {
        /// <summary>
        /// ثبت سفر تاریخ‌دار با پرداخت اولیه انجام می‌شود.
        /// </summary>
        [HttpPost]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public IActionResult Post() => Ok(new BaseResultDto(false,
            "برای ثبت سفر تاریخ‌دار از مسیر پرداخت پت‌رسان استفاده کنید.", 4605));
    }
}
