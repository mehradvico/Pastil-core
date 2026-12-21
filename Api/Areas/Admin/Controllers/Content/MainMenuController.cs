using Application.Common.Dto.Input;
using Application.Common.Dto.Result;
using Application.Services.Content.MainMenuSrv.Dto;
using Application.Services.Content.MainMenuSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers
{
    /// <summary>صفحه اصلی</summary>
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class MainMenuController(IMainMenuService service) : ControllerBase
    {
        /// <summary>فهرست کارت‌های صفحه اصلی</summary>
        [HttpGet]
        [ProducesResponseType(typeof(BaseSearchDto<MainMenuDto>), 200)]
        public IActionResult Get([FromQuery] BaseInputDto input) => Ok(service.Search(input));

        /// <summary>جزئیات کارت صفحه اصلی</summary>
        [HttpGet("{id:long}")]
        [ProducesResponseType(typeof(BaseResultDto<MainMenuDto>), 200)]
        public async Task<IActionResult> Get(long id) => Ok(await service.FindAsync(id));

        /// <summary>افزودن کارت صفحه اصلی</summary>
        [HttpPost]
        [ProducesResponseType(typeof(BaseResultDto<MainMenuDto>), 200)]
        public async Task<IActionResult> Post([FromBody] MainMenuDto dto) => Ok(await service.CreateAsync(dto));

        /// <summary>ویرایش کارت صفحه اصلی</summary>
        [HttpPut]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Put([FromBody] MainMenuDto dto) => Ok(await service.UpdateAsync(dto));

        /// <summary>حذف کارت صفحه اصلی</summary>
        [HttpDelete]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Delete([FromQuery] long id) => Ok(await service.DeleteAsync(id));
    }
}
