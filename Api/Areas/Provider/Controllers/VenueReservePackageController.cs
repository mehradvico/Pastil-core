using Application.Common.Interface;
using Application.Services.ReservePackageSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Provider.Controllers
{
    [Area("Provider")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class VenueReservePackageController : ControllerBase
    {
        private readonly VenueReservePackageService _service;
        private readonly ICurrentUserHelper _user;
        public VenueReservePackageController(VenueReservePackageService service, ICurrentUserHelper user)
        {
            _service = service;
            _user = user;
        }

        [HttpGet("{kind}/{reserveId:long}")]
        public async Task<IActionResult> Get(string kind, long reserveId) =>
            Ok(await _service.GetAsync(kind, reserveId, _user.CurrentUser?.UserId ?? 0, false));

        [HttpPost("{kind}/{reserveId:long}")]
        public async Task<IActionResult> Add(string kind, long reserveId, VenueReservePackageChangeDto dto) =>
            Ok(await _service.AddAsync(kind, reserveId, dto, _user.CurrentUser?.UserId ?? 0, false));

        [HttpPut("{kind}/{reserveId:long}/remove")]
        public async Task<IActionResult> Remove(string kind, long reserveId, VenueReservePackageChangeDto dto) =>
            Ok(await _service.RemoveAsync(kind, reserveId, dto?.PackageId ?? 0, dto?.Reason,
                _user.CurrentUser?.UserId ?? 0, false));
    }
}
