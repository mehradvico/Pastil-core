using Application.Common.Dto.Result;
using Application.Services.Accounting.DriverSrv.Dto;
using System.Threading.Tasks;

namespace Application.Services.Accounting.DriverSrv.Iface;

public interface IDriverOnlineStatusService
{
    Task<BaseResultDto<DriverOnlineStatusDto>> GetAsync(long id);
    Task<BaseResultDto<DriverOnlineStatusDto>> SetAsync(long id, bool online);
}
