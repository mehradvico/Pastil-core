using Application.Common.Dto.Result;
using Application.Common.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Threading.Tasks;

namespace Api.Areas.Driver.Controllers
{
    public class DriverOnlineSetDto { public bool Online { get; set; } }
    public class DriverOnlineStatusDto { public bool Online { get; set; } public DateTime? ExpiresAtUtc { get; set; } }

    [Area("Driver")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class OnlineStatusController : ControllerBase
    {
        private readonly IDataBaseContext _context;
        private readonly ICurrentUserHelper _currentUser;
        public OnlineStatusController(IDataBaseContext context, ICurrentUserHelper currentUser)
        { _context = context; _currentUser = currentUser; }

        [HttpGet]
        public async Task<IActionResult> Get()
        {
            var id = _currentUser.CurrentUser?.DriverId ?? 0;
            var driver = await _context.Drivers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && !x.Deleted);
            if (driver == null) return Ok(new BaseResultDto<DriverOnlineStatusDto>(false, Resource.Notification.AccessDenied, null));
            var now = DateTime.UtcNow;
            return Ok(new BaseResultDto<DriverOnlineStatusDto>(true, new DriverOnlineStatusDto
            { Online = driver.OnlineExpiresAtUtc.HasValue && driver.OnlineExpiresAtUtc.Value > now, ExpiresAtUtc = driver.OnlineExpiresAtUtc }));
        }

        [HttpPut]
        public async Task<IActionResult> Put([FromBody] DriverOnlineSetDto dto)
        {
            var id = _currentUser.CurrentUser?.DriverId ?? 0;
            var driver = await _context.Drivers.AsTracking().FirstOrDefaultAsync(x => x.Id == id && !x.Deleted && x.Active && x.Approved);
            if (driver == null) return Ok(new BaseResultDto<DriverOnlineStatusDto>(false, Resource.Notification.AccessDenied, null));
            var now = DateTime.UtcNow;
            driver.OnlineExpiresAtUtc = dto?.Online == true ? now.AddHours(6) : now;
            await _context.SaveChangesAsync();
            return Ok(new BaseResultDto<DriverOnlineStatusDto>(true, new DriverOnlineStatusDto
            { Online = dto?.Online == true, ExpiresAtUtc = driver.OnlineExpiresAtUtc }));
        }
    }
}
