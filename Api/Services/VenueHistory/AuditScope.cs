using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Api.Services.VenueHistory;

internal sealed record AuditScope(string Kind, long Id, EntityEntry? GeneratedRoot = null)
{
    public long ResolvedId => GeneratedRoot == null ? Id : Convert.ToInt64(GeneratedRoot.Property("Id").CurrentValue);
}
