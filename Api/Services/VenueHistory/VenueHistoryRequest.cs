namespace Api.Services.VenueHistory;

internal sealed class VenueHistoryRequest
{
    public const string ItemKey = "Pastil.VenueHistory";
    public required long ActorUserId { get; init; }
    public required long OwnerUserId { get; init; }
    public required string ActorName { get; init; }
    public long? ProviderId { get; init; }
    public int SavedEvents { get; set; }
    public bool BulkMutation { get; set; }
    public bool InsertingAudit { get; set; }
    public static VenueHistoryRequest? Get(IHttpContextAccessor accessor) =>
        accessor.HttpContext?.Items.TryGetValue(ItemKey, out var value) == true ? value as VenueHistoryRequest : null;
}
