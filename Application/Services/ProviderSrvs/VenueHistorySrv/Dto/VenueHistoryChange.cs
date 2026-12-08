namespace Application.Services.ProviderSrvs.VenueHistorySrv.Dto;

#nullable enable

public sealed record VenueHistoryChange(string Field, string? Before, string? After, bool Redacted = false);
