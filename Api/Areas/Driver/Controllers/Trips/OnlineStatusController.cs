using Application.Services.Accounting.DriverSrv.Iface;
using Application.Common.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace Api.Areas.Driver.Controllers
{
    public class DriverOnlineSetDto { public bool Online { get; set; } }

    [Area("Driver")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class OnlineStatusController : ControllerBase
    {
        private readonly IDriverOnlineStatusService _status;
        private readonly ICurrentUserHelper _currentUser;

        public OnlineStatusController(IDriverOnlineStatusService status, ICurrentUserHelper currentUser)
        {
            _status = status;
            _currentUser = currentUser;
        }

        [HttpGet]
        public async Task<IActionResult> Get() =>
            Ok(await _status.GetAsync(_currentUser.CurrentUser?.DriverId ?? 0));

        [HttpPut]
        public async Task<IActionResult> Put([FromBody] DriverOnlineSetDto dto) =>
            Ok(await _status.SetAsync(_currentUser.CurrentUser?.DriverId ?? 0, dto?.Online == true));
    }
}
