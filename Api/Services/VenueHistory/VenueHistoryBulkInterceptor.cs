using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Api.Services.VenueHistory;

/// <summary>Only observes bulk-command metadata and affected rows; SQL and parameters are never retained.</summary>
public sealed class VenueHistoryBulkInterceptor(IHttpContextAccessor accessor) : DbCommandInterceptor
{
    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        Observe(eventData, result);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        Observe(eventData, result);
        return ValueTask.FromResult(result);
    }

    private void Observe(CommandExecutedEventData data, int affected)
    {
        if (affected <= 0) return;
        var source = data.CommandSource.ToString();
        var request = VenueHistoryRequest.Get(accessor);
        if (request != null && !request.InsertingAudit && source is "ExecuteUpdate" or "ExecuteDelete" or "ExecuteSqlRaw") request.BulkMutation = true;
    }
}
