using Application.Common.Dto.Result;
using Application.Services.Accounting.DriverSrv.Dto;
using System;
using Application.Common.Interface;
using Application.Services.Accounting.DriverSrv.Iface;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Accounting.DriverSrv;

public sealed class DriverOnlineStatusService(IDataBaseContext _context) : IDriverOnlineStatusService
{
    public async Task<BaseResultDto<DriverOnlineStatusDto>> GetAsync(long id)
    {
        var driver = await _context.Drivers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && !x.Deleted);
        if (driver == null)
            return new BaseResultDto<DriverOnlineStatusDto>(false, Resource.Notification.AccessDenied, null);

        var now = DateTime.UtcNow;
        return new BaseResultDto<DriverOnlineStatusDto>(true, new DriverOnlineStatusDto
        {
            Online = driver.OnlineExpiresAtUtc.HasValue && driver.OnlineExpiresAtUtc.Value > now,
            ExpiresAtUtc = driver.OnlineExpiresAtUtc
        });
    }

    public async Task<BaseResultDto<DriverOnlineStatusDto>> SetAsync(long id, bool online)
    {
        var driver = await _context.Drivers.AsTracking().FirstOrDefaultAsync(x => x.Id == id && !x.Deleted && x.Active && x.Approved);
        if (driver == null)
            return new BaseResultDto<DriverOnlineStatusDto>(false, Resource.Notification.AccessDenied, null);

        var now = DateTime.UtcNow;
        driver.OnlineExpiresAtUtc = online ? now.AddHours(6) : now;
        await _context.SaveChangesAsync();

        return new BaseResultDto<DriverOnlineStatusDto>(true, new DriverOnlineStatusDto
        {
            Online = online,
            ExpiresAtUtc = driver.OnlineExpiresAtUtc
        });
    }
}
