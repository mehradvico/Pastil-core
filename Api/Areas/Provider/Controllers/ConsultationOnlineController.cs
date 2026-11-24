using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.CommunicationSrvs.ConsultationOnlineSrv;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace Api.Areas.Provider.Controllers
{
    public class ConsultationOnlineSetDto
    {
        public bool Online { get; set; }
        // اختیاری: فقط وقتی کاربر عضو فعال چند کلینیک باشد لازم است
        public long? ProviderId { get; set; }
    }

    /// <summary>
    /// «من آنلاینم» برای مشاوره آنلاین
    /// </summary>
    /// <remarks>دکتر/اپراتور عضو کلینیک وضعیت خودش را روشن یا خاموش می‌کند؛ روشن‌کردن حداکثر ۳ ساعت اعتبار دارد</remarks>
    [Area("Provider")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class ConsultationOnlineController : ControllerBase
    {
        private readonly IConsultationOnlineService _service;
        private readonly ICurrentUserHelper _currentUser;

        public ConsultationOnlineController(IConsultationOnlineService service, ICurrentUserHelper currentUser)
        {
            _service = service;
            _currentUser = currentUser;
        }

        /// <summary>وضعیت آنلاین من</summary>
        [HttpGet]
        [ProducesResponseType(typeof(BaseResultDto<ConsultationOnlineStatusDto>), 200)]
        public async Task<IActionResult> Get([FromQuery] long? providerId)
        {
            var ownId = _currentUser.CurrentUser.ProviderId;
            if (ownId is not > 0 || (providerId.HasValue && providerId != ownId)) return Forbid();
            return Ok(await _service.GetMineAsync(_currentUser.CurrentUser.UserId, ConsultationOwner.Provider(ownId.Value)));
        }

        [HttpPut]
        [ProducesResponseType(typeof(BaseResultDto<ConsultationOnlineStatusDto>), 200)]
        public async Task<IActionResult> Put([FromBody] ConsultationOnlineSetDto dto)
        {
            var ownId = _currentUser.CurrentUser.ProviderId;
            if (ownId is not > 0 || (dto?.ProviderId != null && dto.ProviderId != ownId)) return Forbid();
            return Ok(await _service.SetMineAsync(_currentUser.CurrentUser.UserId, ConsultationOwner.Provider(ownId.Value), dto?.Online ?? false));
        }
    }
}
