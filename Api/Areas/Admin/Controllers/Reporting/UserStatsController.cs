using Application.Services.CommonSrv.DashboardSrv.Dto;
using Application.Services.CommonSrv.DashboardSrv.Iface;
using Application.Common.Dto.Result;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers
{
    /// <summary>
    /// آمار زنده‌ی تعداد کاربران برای داشبورد پنل (شمارنده‌ی رو به رشد)
    /// </summary>
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class UserStatsController : ControllerBase
    {
        private readonly IUserStatsService _service;

        public UserStatsController(IUserStatsService service) => _service = service;

        [HttpGet]
        [ProducesResponseType(typeof(BaseResultDto<UserStatsDto>), 200)]
        public async Task<IActionResult> Get([FromServices] IAuthorizationService authorization,
            [FromQuery] bool includeRecentProfiles = false,
            [FromQuery] bool includeRecentPetPhotos = false)
        {
            var dto = await _service.GetAsync();
            if ((includeRecentProfiles || includeRecentPetPhotos) &&
                (await authorization.AuthorizeAsync(User, global::Api.Authorization.PolicyNames.AdminOnly)).Succeeded)
            {
                if (includeRecentProfiles)
                    dto.RecentProfilePhotos = await _service.GetRecentProfilePhotosAsync(HttpContext.RequestAborted);
                if (includeRecentPetPhotos)
                    dto.RecentPetPhotos = await _service.GetRecentPetPhotosAsync(HttpContext.RequestAborted);
            }

            return Ok(new BaseResultDto<UserStatsDto>(true, dto));
        }
    }
}
