using Application.Services.CommonSrv.PushSubscriptionSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers
{
    /// <summary>
    /// عیب‌یابی پوش نوتیفیکیشن
    /// </summary>
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class PushDiagnosticsController : ControllerBase
    {
        private readonly IPushDiagnosticsService _service;

        public PushDiagnosticsController(IPushDiagnosticsService service) => _service = service;

        /// <summary>
        /// وضعیت آمادگی سرور برای ارسال پوش + آمار دستگاه‌های ثبت‌شده.
        /// برای عیب‌یابی سریع «چرا پوش نمی‌رسد» بدون نیاز به دسترسی به دیتابیس.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] long? userId) => Ok(await _service.GetAsync(userId));
    }
}
