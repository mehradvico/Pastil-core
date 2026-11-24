using Application.Common.Dto.Result;
using Application.Services.CoachSrvs.CoachReserveMessageSrv.Dto;
using Application.Services.CoachSrvs.CoachReserveMessageSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    /// <summary>
    /// ثبت خوانده شدن پیام‌های چت خدمات آنلاین
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class CoachReserveMessageReadController : ControllerBase
    {
        private readonly ICoachReserveMessageService _reserveMessageService;

        public CoachReserveMessageReadController(ICoachReserveMessageService reserveMessageService)
        {
            _reserveMessageService = reserveMessageService;
        }

        [HttpPut]
        [ProducesResponseType(typeof(BaseResultDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> Put([FromBody] CoachReserveMessageReadDto dto)
        {
            var result = await _reserveMessageService.UpdateReadDto(dto);
            return Ok(result);
        }
    }
}
