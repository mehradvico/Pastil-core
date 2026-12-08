using System;
using System.Collections.Generic;

namespace Application.Services.ProviderSrvs.VenueHistorySrv.Dto;

#nullable enable

public sealed record VenueChangeHistoryPage(List<VenueChangeHistoryItem> Items, int TotalCount, int PageIndex, int PageSize);
public sealed record VenueChangeHistoryItem(long Id, DateTime OccurredAtUtc, long ActorUserId, string? ActorName,
    string Action, string EntityType, string? EntityId, List<VenueHistoryChange> Changes, string Source);
