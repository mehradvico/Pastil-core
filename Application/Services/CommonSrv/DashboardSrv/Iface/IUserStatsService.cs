using System.Collections.Generic;
using System.Threading;
using Application.Services.CommonSrv.DashboardSrv.Dto;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.DashboardSrv.Iface;

public interface IUserStatsService
{
    Task<UserStatsDto> GetAsync();
    Task<List<string>> GetRecentProfilePhotosAsync(CancellationToken cancellationToken);
    Task<List<RecentPetPhotoDto>> GetRecentPetPhotosAsync(CancellationToken cancellationToken);
}
