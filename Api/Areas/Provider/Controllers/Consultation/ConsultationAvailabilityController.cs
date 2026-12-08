using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.ConsultationSrvs.ConsultationBookingSrv.Dto;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using Application.Services.ConsultationSrvs.ConsultationBookingSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Api.Areas.Provider.Controllers
{
    /// <summary>
    /// ساعت‌های کاری هفتگی کلینیک برای «مشاوره آنلاین قابل‌رزرو» توسط مالک کلینیک
    /// </summary>
    [Area("Provider")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class ConsultationAvailabilityController : ControllerBase
    {
        private readonly IConsultationBookingService _service;
        private readonly ICurrentUserHelper _currentUserHelper;

        public ConsultationAvailabilityController(IConsultationBookingService service, ICurrentUserHelper currentUserHelper)
        {
            _service = service;
            _currentUserHelper = currentUserHelper;
        }

        private long? ProviderId
        {
            get
            {
                var id = _currentUserHelper.CurrentUser.ProviderId;
                return id.HasValue && id.Value > 0 ? id : null;
            }
        }

        /// <summary>برنامه‌ی هفتگی کلینیک من (WeekDayId ۱ شنبه … ۷ جمعه، ساعت «HH:mm»)</summary>
        [HttpGet]
        [ProducesResponseType(typeof(BaseResultDto<List<ConsultationAvailabilityWindowDto>>), 200)]
        public async Task<IActionResult> Get()
        {
            if (ProviderId is not { } providerId)
                return Forbid();

            return Ok(await _service.GetAvailabilityAsync(ConsultationOwner.Provider(providerId)));
        }

        /// <summary>جایگزینی کل برنامه‌ی هفتگی (لیست خالی = رزرو بسته). رزروهای قبلی دست نمی‌خورند.</summary>
        [HttpPut]
        [ProducesResponseType(typeof(BaseResultDto<List<ConsultationAvailabilityWindowDto>>), 200)]
        public async Task<IActionResult> Put([FromBody] List<ConsultationAvailabilityWindowDto> windows)
        {
            if (ProviderId is not { } providerId)
                return Forbid();

            return Ok(await _service.SaveAvailabilityAsync(ConsultationOwner.Provider(providerId), windows));
        }
    }
}
