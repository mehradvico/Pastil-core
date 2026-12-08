using Application.Services.CommonSrv.DashboardSrv.Iface;
using Application.Common.Dto.Result;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers
{
    [Area("Admin"), Route("api/[area]/[controller]"), ApiController,
     Authorize(Policy = global::Api.Authorization.PolicyNames.AdminOnly)]
    public class DashboardController : ControllerBase
    {
        private readonly IDashboardService _service;

        public DashboardController(IDashboardService service) => _service = service;

        [HttpGet]
        [ProducesResponseType(typeof(BaseResultDto<DashboardDto>), StatusCodes.Status200OK)]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Get(CancellationToken ct) =>
            Ok(new BaseResultDto<DashboardDto>(true, await _service.GetAsync(ct)));
    }
}
