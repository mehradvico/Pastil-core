using Application.Common.Enumerable;
using Application.Services.Content.BannerSrv.Dto;
using Application.Services.Content.BannerSrv.Iface;
using Application.Services.Content.MainMenuSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    /// <summary>
    /// مرتبط با بنر ها
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [AllowAnonymous]
    public class BannerController : ControllerBase
    {
        private readonly IBannerService bannerService;
        private readonly IMainMenuService mainMenuService;
        /// <summary>
        /// مرتبط با بنر ها
        /// </summary>
        public BannerController(IBannerService bannerService, IMainMenuService mainMenuService)
        {
            this.bannerService = bannerService;
            this.mainMenuService = mainMenuService;
        }


        /// <summary>
        /// جستجو
        /// </summary>
        [HttpGet]
        [CustomOutputCache(CacheTypeEnum.BannerSearch)]
        [ProducesResponseType(typeof(BannerSearchDto), 200)]
        public IActionResult Get([FromQuery] BannerInputDto dto)
        {
            dto.Available = true;
            dto.ShowToApp = true;
            var post = mainMenuService.TrySearchLegacyBanners(dto) ?? bannerService.Search(dto);
            return Ok(post);
        }
    }
}
