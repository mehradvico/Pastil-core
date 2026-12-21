using Application.Common.Dto.Input;
using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Services.Content.MainMenuSrv.Dto;
using Application.Services.Content.MainMenuSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    /// <summary>کارت‌های صفحه اصلی</summary>
    [Route("api/[controller]")]
    [ApiController]
    [AllowAnonymous]
    public class MainMenuController(IMainMenuService service) : ControllerBase
    {
        /// <summary>کارت‌های فعال صفحه اصلی به ترتیب اولویت</summary>
        [HttpGet]
        [ProducesResponseType(typeof(BaseSearchDto<MainMenuDto>), 200)]
        public IActionResult Get([FromQuery] BaseInputDto input)
        {
            input.Available = true;
            input.SortBy = SortEnum.LessPriority;
            return Ok(service.Search(input));
        }
    }
}
