using Application.Common.Dto.Result;
using Application.Services.ClinicSrvs.ClinicReserveMessageReactionSrv.Dto;
using Application.Services.ClinicSrvs.ClinicReserveMessageReactionSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    /// <summary>
    /// مدیریت ری‌اکشن‌های پیام چت خدمات آنلاین
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class ClinicReserveMessageReactionController : ControllerBase
    {
        private readonly IClinicReserveMessageReactionService _reserveMessageReactionService;

        public ClinicReserveMessageReactionController(IClinicReserveMessageReactionService reserveMessageReactionService)
        {
            _reserveMessageReactionService = reserveMessageReactionService;
        }

        [HttpGet("{id}")]
        [ProducesResponseType(typeof(BaseResultDto<ClinicReserveMessageReactionVDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Get(long id)
        {
            var result = await _reserveMessageReactionService.FindAsyncVDto(id);
            return Ok(result);
        }

        [HttpGet]
        [ProducesResponseType(typeof(ClinicReserveMessageReactionSearchDto), StatusCodes.Status200OK)]
        public IActionResult Get([FromQuery] ClinicReserveMessageReactionInputDto dto)
        {
            var result = _reserveMessageReactionService.Search(dto);
            return Ok(result);
        }

        [HttpPost]
        [ProducesResponseType(typeof(BaseResultDto<ClinicReserveMessageReactionDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Post([FromBody] ClinicReserveMessageReactionDto dto)
        {
            var result = await _reserveMessageReactionService.InsertAsyncDto(dto);
            return Ok(result);
        }

        [HttpDelete]
        [ProducesResponseType(typeof(BaseResultDto), StatusCodes.Status200OK)]
        public IActionResult Delete(long id)
        {
            var result = _reserveMessageReactionService.DeleteDto(id);
            return Ok(result);
        }
    }
}
