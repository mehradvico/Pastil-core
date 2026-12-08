using Application.Services.ProviderSrvs.VenueHistorySrv.Dto;
using System.Threading;
using System;
using System.Text.Json;
using System.Collections.Generic;
using Application.Common.Interface;
using Application.Services.ProviderSrvs.VenueHistorySrv.Iface;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ProviderSrvs.VenueHistorySrv;

public sealed class VenueChangeHistoryService(IDataBaseContext db) : IVenueChangeHistoryService
{
    public async Task<VenueChangeHistoryPage> GetAsync(string kind, long id, int pageIndex, int pageSize, CancellationToken cancellationToken)
    {
        var venue = kind switch
        {
            "clinic" => await db.Clinics.IgnoreQueryFilters().Where(v => v.Id == id).Select(v => new VenueOwner(v.ProviderId)).FirstOrDefaultAsync(cancellationToken),
            "coach" => await db.Coaches.IgnoreQueryFilters().Where(v => v.Id == id).Select(v => new VenueOwner(v.ProviderId)).FirstOrDefaultAsync(cancellationToken),
            "groomer" => await db.Groomers.IgnoreQueryFilters().Where(v => v.Id == id).Select(v => new VenueOwner(v.ProviderId)).FirstOrDefaultAsync(cancellationToken),
            "pansion" => await db.Pansions.IgnoreQueryFilters().Where(v => v.Id == id).Select(v => new VenueOwner(v.ProviderId)).FirstOrDefaultAsync(cancellationToken),
            "school" => await db.Schools.IgnoreQueryFilters().Where(v => v.Id == id).Select(v => new VenueOwner(v.ProviderId)).FirstOrDefaultAsync(cancellationToken),
            "store" => await db.Stores.IgnoreQueryFilters().Where(v => v.Id == id).Select(v => new VenueOwner(v.ProviderId)).FirstOrDefaultAsync(cancellationToken),
            _ => null
        };
        if (venue == null) return null;
        var query = db.VenueChangeLogs.AsNoTracking().Where(log => (log.ScopeKind == kind && log.ScopeId == id) ||
            (venue.ProviderId.HasValue && log.ScopeKind == "provider" && log.ScopeId == venue.ProviderId.Value));
        var count = await query.CountAsync(cancellationToken);
        var logs = await query.OrderByDescending(log => log.OccurredAtUtc).ThenByDescending(log => log.Id)
            .Skip((pageIndex - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        var items = logs.Select(log => new VenueChangeHistoryItem(log.Id,
            DateTime.SpecifyKind(log.OccurredAtUtc, DateTimeKind.Utc), log.ActorUserId, log.ActorName,
            log.Action, log.EntityType, log.EntityId,
            JsonSerializer.Deserialize<List<VenueHistoryChange>>(log.ChangesJson, VenueHistoryFormat.JsonOptions) ?? new(), log.Source)).ToList();
        return new(items, count, pageIndex, pageSize);
    }

    private sealed record VenueOwner(long? ProviderId);
}
