using Application.Common.Dto.Result;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.DashboardSrv.Iface;

public interface IDashboardService
{
    Task<DashboardDto> GetAsync(CancellationToken ct);
}
