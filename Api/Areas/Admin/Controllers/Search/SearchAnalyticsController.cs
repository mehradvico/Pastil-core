using Application.Services.CommonSrv.SearchSrv.Iface;
using Application.Common.Dto.Result;
using Application.Services.CommonSrv.SearchSrv.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers
{
    /// <summary>
    /// آمار عبارت‌های جستجو شده و جستجوهای بدون نتیجه
    /// </summary>
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class SearchAnalyticsController : ControllerBase
    {
        private readonly ISearchAnalyticsService _service;

        public SearchAnalyticsController(ISearchAnalyticsService service) => _service = service;

        /// <summary>
        /// دریافت پرتکرارترین عبارت‌های جستجو
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Get(
            [FromQuery] int days = 30,
            [FromQuery] int take = 50,
            [FromQuery] bool zeroResultOnly = false,
            CancellationToken cancellationToken = default)
        {
            var result = await _service.GetAsync(days, take, zeroResultOnly, cancellationToken);
            return Ok(new BaseResultDto<List<SearchAnalyticsDto>>(true, result));
        }
    }
}
