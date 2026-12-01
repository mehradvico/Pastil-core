using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Api.Services.VenueHistory;

public sealed record VenueHistoryChange(string Field, string? Before, string? After, bool Redacted = false);

internal sealed record AuditScope(string Kind, long Id, EntityEntry? GeneratedRoot = null)
{
    public long ResolvedId => GeneratedRoot == null ? Id : Convert.ToInt64(GeneratedRoot.Property("Id").CurrentValue);
}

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

internal static class VenueHistorySupport
{
    internal static readonly HashSet<string> VenueKinds = new(StringComparer.Ordinal)
        { "clinic", "coach", "groomer", "pansion", "school", "store" };
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Regex PrivateField = new(
        "password|token|secret|bank|iban|sheba|card|account|naturalcode|national|mobile|phone|email|address|message|note|text|content|codevalue|requestcode",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly HashSet<string> PublicTextFields = new(StringComparer.OrdinalIgnoreCase)
        { "Name", "Label", "Title", "Slug", "Discription", "Description", "Regulations", "OpenHour", "CloseHour" };

    internal static string? SafeValue(IEntityType entity, IProperty property, object? value)
    {
        if (value == null || PrivateField.IsMatch(property.Name)) return null;
        var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        if (type == typeof(string))
        {
            // Only public catalog/profile text is copied. Private messages, notes, credentials and bank values never are.
            var name = entity.ClrType.Name;
            var publicEntity = VenueKinds.Contains(name.ToLowerInvariant()) ||
                name is "Product" or "ClinicService" or "CoachService" or "GroomerService" or "SchoolCourse";
            return publicEntity && PublicTextFields.Contains(property.Name) ? Limit((string)value, 1000) : null;
        }
        if (type.IsEnum || type == typeof(bool) || type.IsPrimitive || type == typeof(decimal) ||
            type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(Guid))
            return value is DateTime date ? date.ToString("O", CultureInfo.InvariantCulture) :
                value is DateTimeOffset offset ? offset.ToString("O", CultureInfo.InvariantCulture) :
                Convert.ToString(value, CultureInfo.InvariantCulture);
        return null;
    }

    internal static string Limit(string value, int length) => value.Length <= length ? value : value[..length];

    internal static bool IsRedacted(IEntityType entity, IProperty property, object? before, object? after) =>
        PrivateField.IsMatch(property.Name) ||
        (before != null && SafeValue(entity, property, before) == null) ||
        (after != null && SafeValue(entity, property, after) == null);

    internal static string? EntityId(EntityEntry entry)
    {
        var keys = entry.Metadata.FindPrimaryKey()?.Properties;
        if (keys == null) return null;
        return Limit(string.Join(",", keys.Select(p => Convert.ToString(entry.Property(p.Name).CurrentValue, CultureInfo.InvariantCulture))), 200);
    }

    internal static async ValueTask<PropertyValues?> DatabaseValues(EntityEntry entry, bool async, CancellationToken ct) =>
        async ? await entry.GetDatabaseValuesAsync(ct) : entry.GetDatabaseValues();

    internal static async ValueTask<List<AuditScope>> ResolveScopes(
        DbContext db, EntityEntry entry, PropertyValues values, bool async, CancellationToken ct,
        HashSet<string>? visited = null, int depth = 0)
    {
        var result = new List<AuditScope>();
        if (depth > 6) return result;
        var name = entry.Metadata.ClrType.Name;
        if (name is "User" or "Pet" or "Picture" or "Code" or "City" or "State" or "Neighborhood") return result;
        var kind = name.ToLowerInvariant();
        if (VenueKinds.Contains(kind) || name == "Provider")
        {
            var id = Convert.ToInt64(values["Id"] ?? 0);
            if (id > 0) result.Add(new(kind, id));
            else if (entry.State == EntityState.Added) result.Add(new(kind, 0, entry));
            return result;
        }
        visited ??= new(StringComparer.Ordinal);
        var key = entry.Metadata.Name + ":" + string.Join(",", entry.Metadata.FindPrimaryKey()?.Properties.Select(p => values[p.Name]) ?? Array.Empty<object>());
        if (visited.Count >= 80 || !visited.Add(key)) return result;

        // Reservation helpers intentionally use polymorphic Kind/ReserveId (or Kind/VenueId), without EF foreign keys.
        if (entry.Metadata.FindProperty("Kind") != null && values["Kind"] is string referenceKind && VenueKinds.Contains(referenceKind.ToLowerInvariant()))
        {
            var referenceProperty = entry.Metadata.FindProperty("VenueId") ?? entry.Metadata.FindProperty("ReserveId");
            if (referenceProperty != null && Convert.ToInt64(values[referenceProperty.Name] ?? 0) > 0)
                result.AddRange(await ResolveReference(db, referenceKind, Convert.ToInt64(values[referenceProperty.Name]),
                    referenceProperty.Name == "ReserveId", async, ct, visited, depth));
        }

        foreach (var foreignKey in entry.Metadata.GetForeignKeys())
        {
            // Shared users/pets/lookups are never ownership paths (e.g. a pet's referral clinic is unrelated).
            if (!CanReachScope(foreignKey.PrincipalEntityType, new HashSet<string>(), 0)) continue;
            var keys = foreignKey.Properties.Select(p => values[p.Name]).ToArray();
            if (keys.Any(x => x == null)) continue;
            if (!foreignKey.PrincipalKey.IsPrimaryKey()) continue;
            var existing = db.ChangeTracker.Entries().FirstOrDefault(e => e.Metadata == foreignKey.PrincipalEntityType &&
                foreignKey.PrincipalKey.Properties.Select((p, i) => Equals(e.Property(p.Name).CurrentValue, keys[i])).All(x => x));
            object? principal = existing?.Entity;
            if (principal == null)
                principal = async ? await db.FindAsync(foreignKey.PrincipalEntityType.ClrType, keys, ct) : db.Find(foreignKey.PrincipalEntityType.ClrType, keys);
            if (principal == null) continue;
            var parent = db.Entry(principal);
            try
            {
                result.AddRange(await ResolveScopes(db, parent, parent.CurrentValues, async, ct, visited, depth + 1));
            }
            finally
            {
                if (existing == null) parent.State = EntityState.Detached;
            }
        }
        // A concrete venue is more specific than its provider; never spread a venue event to sibling venues.
        if (result.Any(x => x.Kind != "provider")) result.RemoveAll(x => x.Kind == "provider");
        return result.Distinct().ToList();
    }

    internal static async ValueTask<List<AuditScope>> ResolveReference(DbContext db, string kind, long id, bool reservation,
        bool async, CancellationToken ct, HashSet<string>? visited = null, int depth = 0)
    {
        if (!VenueKinds.Contains(kind.ToLowerInvariant()) || id <= 0) return new();
        var typeName = kind + (reservation ? "Reserve" : "");
        var type = db.Model.GetEntityTypes().FirstOrDefault(t => t.ClrType.Name.Equals(typeName, StringComparison.OrdinalIgnoreCase));
        if (type == null) return new();
        var existing = db.ChangeTracker.Entries().FirstOrDefault(e => e.Metadata == type && Equals(e.Property("Id").CurrentValue, id));
        var entity = existing?.Entity ?? (async ? await db.FindAsync(type.ClrType, new object[] { id }, ct) : db.Find(type.ClrType, id));
        if (entity == null) return new();
        var entry = db.Entry(entity);
        try { return await ResolveScopes(db, entry, entry.CurrentValues, async, ct, visited, depth + 1); }
        finally { if (existing == null) entry.State = EntityState.Detached; }
    }

    private static bool CanReachScope(IEntityType type, HashSet<string> seen, int depth)
    {
        var name = type.ClrType.Name;
        if (VenueKinds.Contains(name.ToLowerInvariant()) || name == "Provider") return true;
        if (depth > 6 || !seen.Add(type.Name) || name is "User" or "Pet" or "Picture" or "Code" or "City" or "State" or "Neighborhood") return false;
        return type.GetForeignKeys().Any(fk => CanReachScope(fk.PrincipalEntityType, new HashSet<string>(seen), depth + 1));
    }

    internal static async ValueTask Insert(DbContext db, VenueHistoryRequest request, AuditScope scope, DateTime at,
        string action, string entityType, string? entityId, string changes, string source, bool async, CancellationToken ct)
    {
        if (scope.ResolvedId <= 0) return;
        FormattableString sql = $@"INSERT INTO [VenueChangeLogs]
([OccurredAtUtc], [ActorUserId], [ActorName], [ScopeKind], [ScopeId], [Action], [EntityType], [EntityId], [ChangesJson], [Source])
VALUES ({at}, {request.ActorUserId}, {request.ActorName}, {scope.Kind}, {scope.ResolvedId}, {action}, {entityType}, {entityId}, {changes}, {source})";
        var previous = request.InsertingAudit;
        request.InsertingAudit = true;
        try
        {
            if (async) await db.Database.ExecuteSqlInterpolatedAsync(sql, ct);
            else db.Database.ExecuteSqlInterpolated(sql);
        }
        finally { request.InsertingAudit = previous; }
    }
}
