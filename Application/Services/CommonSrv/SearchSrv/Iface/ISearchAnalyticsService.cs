using System.Collections.Generic;
using System.Threading;
using Application.Services.CommonSrv.SearchSrv.Dto;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.SearchSrv.Iface;

public interface ISearchAnalyticsService
{
    Task<List<SearchAnalyticsDto>> GetAsync(int days, int take, bool zeroResultOnly, CancellationToken cancellationToken);
}
