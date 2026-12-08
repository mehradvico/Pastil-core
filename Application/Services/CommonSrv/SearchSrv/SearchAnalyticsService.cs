using System.Collections.Generic;
using System.Threading;
using Application.Services.CommonSrv.SearchSrv.Dto;
using System;
using Application.Common.Interface;
using Application.Services.CommonSrv.SearchSrv.Iface;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.CommonSrv.SearchSrv;

public sealed class SearchAnalyticsService(IDataBaseContext _context) : ISearchAnalyticsService
{
    public async Task<List<SearchAnalyticsDto>> GetAsync(int days, int take, bool zeroResultOnly, CancellationToken cancellationToken)
    {
        days = Math.Clamp(days, 1, 365);
        take = Math.Clamp(take, 1, 200);
        var fromDate = DateTime.UtcNow.AddDays(-days);

        var query = _context.SearchQueryLogs
            .AsNoTracking()
            .Where(item => item.CreateDateUtc >= fromDate);

        if (zeroResultOnly)
            query = query.Where(item => item.ResultCount == 0);

        var result = await query
            .GroupBy(item => new { item.NormalizedQuery, item.Channel })
            .Select(group => new SearchAnalyticsDto
            {
                Query = group.Key.NormalizedQuery,
                Channel = group.Key.Channel,
                SearchCount = group.Count(),
                ZeroResultCount = group.Count(item => item.ResultCount == 0),
                AverageResultCount = group.Average(item => item.ResultCount),
                AverageTookMilliseconds = group.Average(item => item.TookMilliseconds),
                LastSearchDateUtc = group.Max(item => item.CreateDateUtc)
            })
            .OrderByDescending(item => item.SearchCount)
            .ThenByDescending(item => item.LastSearchDateUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
        return result;
    }
}
