using Application.Common.Dto.Result;
using Application.Services.CoachSrvs.CoachReserveMessageAttachmentSrv.Dto;
using Application.Services.CoachSrvs.CoachReserveMessageAttachmentSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    /// <summary>
    /// مدیریت فایل‌های پیام چت خدمات آنلاین
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class CoachReserveMessageAttachmentController : ControllerBase
    {
        private readonly ICoachReserveMessageAttachmentService _reserveMessageAttachmentService;

        public CoachReserveMessageAttachmentController(ICoachReserveMessageAttachmentService reserveMessageAttachmentService)
        {
            _reserveMessageAttachmentService = reserveMessageAttachmentService;
        }

        [HttpGet("{id}")]
        [ProducesResponseType(typeof(BaseResultDto<CoachReserveMessageAttachmentVDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Get(long id)
        {
            var result = await _reserveMessageAttachmentService.FindAsyncVDto(id);
            return Ok(result);
        }

        [HttpGet]
        [ProducesResponseType(typeof(CoachReserveMessageAttachmentSearchDto), StatusCodes.Status200OK)]
        public IActionResult Get([FromQuery] CoachReserveMessageAttachmentInputDto dto)
        {
            var result = _reserveMessageAttachmentService.Search(dto);
            return Ok(result);
        }

        [HttpPost]
        [ProducesResponseType(typeof(BaseResultDto<CoachReserveMessageAttachmentDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Post([FromBody] CoachReserveMessageAttachmentDto dto)
        {
            var result = await _reserveMessageAttachmentService.InsertAsyncDto(dto);
            return Ok(result);
        }

        [HttpDelete]
        [ProducesResponseType(typeof(BaseResultDto), StatusCodes.Status200OK)]
        public IActionResult Delete(long id)
        {
            var result = _reserveMessageAttachmentService.DeleteDto(id);
            return Ok(result);
        }
    }
}
