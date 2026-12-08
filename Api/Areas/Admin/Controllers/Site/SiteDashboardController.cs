using Application.Services.CommonSrv.DashboardSrv.Iface;
using Application.Common.Dto.Result;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers
{
    /// <summary>
    /// ورود و داشبورد مدیریت سایت
    /// </summary>
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class SiteDashboardController : ControllerBase
    {
        private readonly ISiteDashboardService _service;

        public SiteDashboardController(ISiteDashboardService service) => _service = service;

        /// <summary>
        /// بررسی دسترسی کاربر به پنل مدیریت سایت
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] bool accessOnly = false)
        {
            if (accessOnly)
            {
                return Ok(new { isSuccess = true });
            }

            return Ok(new BaseResultDto<SiteDashboardDto>(true, await _service.GetAsync()));
        }
    }
}
