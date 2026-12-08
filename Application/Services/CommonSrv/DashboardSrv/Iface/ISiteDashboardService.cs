using Application.Common.Dto.Result;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.DashboardSrv.Iface;

public interface ISiteDashboardService
{
    Task<SiteDashboardDto> GetAsync();
}
