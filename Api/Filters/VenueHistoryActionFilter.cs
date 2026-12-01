using Api.Authorization;
using Api.Services.VenueHistory;
using Application.Common.CurrentUser;
using Application.Common.Dto.Result;
using Application.Common.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Persistence.Context;
using Persistence.Interface;

namespace Api.Filters;

/// <summary>Records successful panel operations that bypass tracked saves. Does not inspect/retain request bodies.</summary>
public sealed class VenueHistoryActionFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        context.ActionDescriptor.RouteValues.TryGetValue("area", out var area);
        if (!ProviderEndpointPolicy.IsProviderArea(area) || context.HttpContext.User.Identity?.IsAuthenticated != true ||
            HttpMethods.IsGet(context.HttpContext.Request.Method) || HttpMethods.IsHead(context.HttpContext.Request.Method) ||
            HttpMethods.IsOptions(context.HttpContext.Request.Method))
        {
            await next();
            return;
        }

        var services = context.HttpContext.RequestServices;
        var current = services.GetRequiredService<ICurrentUserHelper>().CurrentUser;
        if (current == null) { await next(); return; }
        var db = (DataBaseContext)services.GetRequiredService<IDataBaseContext>();
        var ct = context.HttpContext.RequestAborted;
        var actorId = ProviderActingContext.RealUserId(current);
        var actor = await db.Users.Where(u => u.Id == actorId).Select(u => new { u.FirstName, u.LastName }).FirstOrDefaultAsync(ct);
        if (actorId <= 0 || actor == null) { await next(); return; }
        // Never trust a raw header. ActingProviderId is only set by the authorization filter after membership checks.
        var providerId = await db.Providers.Where(p => p.UserId == current.UserId &&
                (!current.ActingProviderId.HasValue || p.Id == current.ActingProviderId.Value))
            .Select(p => (long?)p.Id).FirstOrDefaultAsync(ct);
        var request = new VenueHistoryRequest
        {
            ActorUserId = actorId, OwnerUserId = current.UserId, ProviderId = providerId,
            ActorName = VenueHistorySupport.Limit(($"{actor.FirstName} {actor.LastName}").Trim(), 200)
        };
        context.HttpContext.Items[VenueHistoryRequest.ItemKey] = request;
        context.ActionDescriptor.RouteValues.TryGetValue("controller", out var controller);
        context.ActionDescriptor.RouteValues.TryGetValue("action", out var action);
        // Resolve before executing so a bulk DELETE still has its original ownership path.
        var scopes = await ResolveOperationScopes(db, context, request, controller ?? "", current.StoreId, ct);
        var executed = await next();
        if (executed.Exception != null && !executed.ExceptionHandled) return;
        if (!Successful(executed)) return;
        if (request.SavedEvents > 0 && !request.BulkMutation) return;
        if (scopes.Count == 0)
        {
            services.GetRequiredService<ILogger<VenueHistoryActionFilter>>().LogWarning(
                "Panel history operation omitted because venue/provider scope was unresolved: {Area}/{Controller}/{Action}", area, controller, action);
            return;
        }
        // Explicitly operation-level: a successful command may be a no-op. Never invent before/after values.
        foreach (var scope in scopes.DistinctBy(s => (s.Kind, s.ResolvedId)))
            await VenueHistorySupport.Insert(db, request, scope, DateTime.UtcNow, "Operation",
                VenueHistorySupport.Limit($"{area}/{controller}/{action}", 160), null, "[]", "ProviderPanelOperation", true, CancellationToken.None);
    }

    private static bool Successful(ActionExecutedContext executed)
    {
        if (executed.Result is ObjectResult result)
        {
            if ((result.StatusCode ?? 200) is < 200 or >= 300) return false;
            if (result.Value is BaseResultDto dto) return dto.IsSuccess;
        }
        else if (executed.Result is StatusCodeResult status && status.StatusCode is < 200 or >= 300) return false;
        return executed.Result != null;
    }

    private static async Task<List<AuditScope>> ResolveOperationScopes(DataBaseContext db, ActionExecutingContext context,
        VenueHistoryRequest request, string controller, long storeId, CancellationToken ct)
    {
        var result = new List<AuditScope>();
        var arguments = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var argument in context.ActionArguments)
        {
            arguments[argument.Key] = argument.Value;
            // Read only IDs needed for ownership resolution, never copy DTO contents into the audit.
            if (argument.Value == null || argument.Value is string || argument.Value.GetType().IsPrimitive) continue;
            foreach (var property in argument.Value.GetType().GetProperties().Where(p => p.CanRead && p.GetIndexParameters().Length == 0 &&
                         p.Name.EndsWith("Id", StringComparison.OrdinalIgnoreCase) &&
                         (p.PropertyType == typeof(long) || p.PropertyType == typeof(long?) || p.PropertyType == typeof(int) || p.PropertyType == typeof(int?))))
                arguments[property.Name] = property.GetValue(argument.Value);
        }

        foreach (var kind in VenueHistorySupport.VenueKinds)
        {
            if (!TryId(arguments, kind + "Id", out var id)) continue;
            var type = db.Model.GetEntityTypes().FirstOrDefault(t => t.ClrType.Name.Equals(kind, StringComparison.OrdinalIgnoreCase));
            if (type != null) result.AddRange(await LoadScopes(db, type, id, ct));
        }
        if (arguments.TryGetValue("kind", out var kindValue) && kindValue is string referenceKind)
        {
            if (TryId(arguments, "reserveId", out var reserveId))
                result.AddRange(await VenueHistorySupport.ResolveReference(db, referenceKind, reserveId, true, true, ct));
            else if (TryId(arguments, "venueId", out var venueId))
                result.AddRange(await VenueHistorySupport.ResolveReference(db, referenceKind, venueId, false, true, ct));
        }

        // Controller prefixes are matched only against an explicit action suffix, not arbitrary substring guesses.
        var suffixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "", "Admin", "Active", "Approve", "Reject", "Cancel", "ChangeStatus", "ChangeState", "Finance", "Settlement", "ChangeDescriptions", "TrackingCode" };
        var entityType = db.Model.GetEntityTypes().Where(t => t.ClrType != typeof(Dictionary<string, object>))
            .Where(t => controller.StartsWith(t.ClrType.Name, StringComparison.OrdinalIgnoreCase) &&
                suffixes.Contains(controller[t.ClrType.Name.Length..]))
            .OrderByDescending(t => t.ClrType.Name.Length).FirstOrDefault();
        context.ActionDescriptor.RouteValues.TryGetValue("action", out var action);
        // These controllers share service and package endpoints. The same numeric ID has different meaning.
        var packageAction = (controller is "ClinicService" or "CoachService" or "GroomerService") &&
            (action is "PostPackage" or "PutPackage" or "PackageActive" or "DeletePackage");
        if (packageAction)
            entityType = db.Model.GetEntityTypes().FirstOrDefault(t => t.ClrType.Name == controller + "Package");
        // A custom action's bare id may identify a nested resource (instructor, skill, package, etc.).
        // Only conventional entity actions may infer the ID's type from the controller name.
        var conventionalEntityAction = action is "Post" or "Put" or "Patch" or "Delete" or "Active" or "PutActive" or
            "SetActive" or "Start" or "Complete" or "Approve" or "Reject" or "Cancel" or "ChangeStatus" or "ChangeState";
        if (entityType != null)
        {
            if (TryId(arguments, entityType.ClrType.Name + "Id", out var id) ||
                ((packageAction || conventionalEntityAction) && TryId(arguments, "id", out id)))
                result.AddRange(await LoadScopes(db, entityType, id, ct));
            foreach (var fk in entityType.GetForeignKeys().Where(f => f.Properties.Count == 1 && f.PrincipalKey.IsPrimaryKey()))
                if (TryId(arguments, fk.Properties[0].Name, out var parentId))
                    result.AddRange(await LoadScopes(db, fk.PrincipalEntityType, parentId, ct));
        }

        context.ActionDescriptor.RouteValues.TryGetValue("area", out var area);
        if (result.Count == 0 && string.Equals(area, "Seller", StringComparison.OrdinalIgnoreCase) && storeId > 0)
            result.Add(new("store", storeId));
        // Only truly provider-wide controllers get provider-wide fallback. Unresolved venue operations are omitted.
        if (result.Count == 0 && request.ProviderId > 0 && controller is "ProviderUser" or "ProviderUserRole" or "ProviderPermission")
            result.Add(new("provider", request.ProviderId.Value));

        var valid = new List<AuditScope>();
        foreach (var scope in result.DistinctBy(x => (x.Kind, x.ResolvedId)))
            if (await OwnedScope(db, scope, request, ct)) valid.Add(scope);
        if (valid.Any(s => s.Kind != "provider")) valid.RemoveAll(s => s.Kind == "provider");
        return valid;
    }

    private static bool TryId(Dictionary<string, object?> values, string key, out long id)
    {
        id = 0;
        return values.TryGetValue(key, out var value) && value != null && long.TryParse(Convert.ToString(value), out id) && id > 0;
    }

    private static async Task<List<AuditScope>> LoadScopes(DataBaseContext db, IEntityType type, long id, CancellationToken ct)
    {
        if (type.FindPrimaryKey()?.Properties.Count != 1 || type.FindPrimaryKey()!.Properties[0].ClrType != typeof(long)) return new();
        var existing = db.ChangeTracker.Entries().FirstOrDefault(e => e.Metadata == type && Equals(e.Property(type.FindPrimaryKey()!.Properties[0].Name).CurrentValue, id));
        var entity = existing?.Entity ?? await db.FindAsync(type.ClrType, new object[] { id }, ct);
        if (entity == null) return new();
        var entry = db.Entry(entity);
        try { return await VenueHistorySupport.ResolveScopes(db, entry, entry.CurrentValues, true, ct); }
        finally { if (existing == null) entry.State = EntityState.Detached; }
    }

    private static async Task<bool> OwnedScope(DataBaseContext db, AuditScope scope, VenueHistoryRequest request, CancellationToken ct) => scope.Kind switch
    {
        "provider" => request.ProviderId == scope.ResolvedId,
        "clinic" => await db.Clinics.AnyAsync(v => v.Id == scope.ResolvedId && v.OwnerId == request.OwnerUserId, ct),
        "coach" => await db.Coaches.AnyAsync(v => v.Id == scope.ResolvedId && v.OwnerId == request.OwnerUserId, ct),
        "groomer" => await db.Groomers.AnyAsync(v => v.Id == scope.ResolvedId && v.OwnerId == request.OwnerUserId, ct),
        "pansion" => await db.Pansions.AnyAsync(v => v.Id == scope.ResolvedId && v.Provider.UserId == request.OwnerUserId, ct),
        "school" => await db.Schools.AnyAsync(v => v.Id == scope.ResolvedId && v.Provider.UserId == request.OwnerUserId, ct),
        "store" => await db.Stores.AnyAsync(v => v.Id == scope.ResolvedId && (v.Provider.UserId == request.OwnerUserId || v.Users.Any(u => u.Id == request.OwnerUserId)), ct),
        _ => false
    };
}
