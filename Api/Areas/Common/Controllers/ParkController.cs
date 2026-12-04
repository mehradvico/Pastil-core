using Application.Common.Dto.Result;
using Application.Services.LocationFields.ParkSrv.Dto;
using Application.Services.LocationFields.ParkSrv.Iface;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Common.Controllers
{
    /// <summary>
    /// مدیریت پارک ها
    /// </summary>
    ///
    [Area("Common")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    public class ParkController : ControllerBase
    {
        [HttpGet("{id:long}")]
        public async Task<IActionResult> Get(long id) => Ok(await ParkService.FindAsyncDto(id));

        private IParkService ParkService;
        /// <summary>
        /// مدیریت پارک ها
        /// </summary>
        ///
        public ParkController(IParkService ParkService)
        {
            this.ParkService = ParkService;
        }
        /// <summary>
        ///  جستجو
        /// </summary>
        /// <returns></returns> 

        [HttpGet]
        [ProducesResponseType(typeof(BaseResultDto<ParkVDto>), 200)]
        public IActionResult Get([FromQuery] ParkInputDto dto)
        {
            dto.PageSize = 50;
            var searchDto = ParkService.Search(dto);
            return Ok(searchDto);
        }

    }
}
