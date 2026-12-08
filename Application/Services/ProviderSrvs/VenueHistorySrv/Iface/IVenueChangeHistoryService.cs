using Application.Services.ProviderSrvs.VenueHistorySrv.Dto;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ProviderSrvs.VenueHistorySrv.Iface;

public interface IVenueChangeHistoryService
{
    Task<VenueChangeHistoryPage> GetAsync(string kind, long id, int pageIndex, int pageSize, CancellationToken cancellationToken);
}
