using Application.Common.Dto.Result;
using Application.Services.CoachSrvs.CoachReserveMessageSrv.Dto;
using Application.Services.CoachSrvs.CoachReserveMessageSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    /// <summary>
    /// چت خدمات آنلاین (رزروکننده و نماینده) — بدون Area چون مجاز بودن رابطه‌محور است، نه نقش‌محور
    /// (دقیقاً مثل Api/Hubs/CallHub.cs که هر دو طرف را از یک نقطه‌ی ورود سرویس می‌دهد).
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class CoachReserveMessageController : ControllerBase
    {
        private readonly ICoachReserveMessageService _reserveMessageService;

        public CoachReserveMessageController(ICoachReserveMessageService reserveMessageService)
        {
            _reserveMessageService = reserveMessageService;
        }

        [HttpGet("{id}")]
        [ProducesResponseType(typeof(BaseResultDto<CoachReserveMessageVDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Get(long id)
        {
            var result = await _reserveMessageService.FindAsyncVDto(id);
            return Ok(result);
        }

        [HttpGet]
        [ProducesResponseType(typeof(CoachReserveMessageSearchDto), StatusCodes.Status200OK)]
        public IActionResult Get([FromQuery] CoachReserveMessageInputDto dto)
        {
            var result = _reserveMessageService.Search(dto);
            return Ok(result);
        }

        [HttpPost]
        [ProducesResponseType(typeof(BaseResultDto<CoachReserveMessageDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Post([FromBody] CoachReserveMessageDto dto)
        {
            var result = await _reserveMessageService.InsertAsyncDto(dto);
            return Ok(result);
        }

        [HttpDelete]
        [ProducesResponseType(typeof(BaseResultDto), StatusCodes.Status200OK)]
        public IActionResult Delete(long id)
        {
            var result = _reserveMessageService.DeleteDto(id);
            return Ok(result);
        }
    }
}
