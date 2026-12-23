using System.Xml.Linq;
using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Common.Security;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Utility.Reflection.Iface;

namespace Api.Hosting;

internal static class AdminAccessStartup
{
    public static async Task InitializeAdminAccessAsync(this WebApplication app, CancellationToken cancellationToken)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var discovery = scope.ServiceProvider.GetRequiredService<IControllerActionDiscoveryService>();
        var xmlPath = Path.Combine(AppContext.BaseDirectory, "MehradVico.Api.xml");
        var comments = System.IO.File.Exists(xmlPath) ? XDocument.Load(xmlPath) : new XDocument(new XElement("doc"));
        var assembly = typeof(AdminAccessStartup).Assembly;
        var registered = discovery.GetControllerActions(assembly, comments)
            .SelectMany(controller => controller.Actions.Select(action => $"{controller.Name}/{action.Name}"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = scope.ServiceProvider.GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors.Items
            .Where(item => item.RouteValues.TryGetValue("area", out var area) &&
                string.Equals(area, "Admin", StringComparison.OrdinalIgnoreCase))
            .Select(item => $"{item.RouteValues["controller"]}/{item.RouteValues["action"]}")
            .Where(key => !registered.Contains(key))
            .Distinct()
            .ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException($"Admin actions missing from the permission catalog: {string.Join(", ", missing)}");

        var result = await discovery.SynchronizePermissionsAsync(assembly, comments, cancellationToken);
        if (result.UnmappedControllers.Count > 0)
            throw new InvalidOperationException($"Admin controllers without permission groups: {string.Join(", ", result.UnmappedControllers)}");

        var db = scope.ServiceProvider.GetRequiredService<IDataBaseContext>();
        await using var transaction = await db.BeginTransactionAsync(cancellationToken);
        await db.AcquireTransactionLockAsync("provision-primary-admin", cancellationToken: cancellationToken);

        if (!await db.Users.IgnoreQueryFilters().AnyAsync(user => user.RoleId == (long)RoleEnum.PrimaryAdmin, cancellationToken))
        {
            var legacyMobiles = SuperAdminIdentity.ConfiguredMobiles(app.Configuration).ToHashSet(StringComparer.Ordinal);
            var legacyAdmins = await db.Users.AsTracking()
                .Where(user => user.RoleId == (long)RoleEnum.Admin && !user.Deleted && !user.Locked)
                .ToListAsync(cancellationToken);
            var primaryAdmins = legacyAdmins
                .Where(user => legacyMobiles.Contains(SuperAdminIdentity.NormalizeMobile(user.Mobile)))
                .ToList();
            var unambiguous = primaryAdmins.GroupBy(user => SuperAdminIdentity.NormalizeMobile(user.Mobile))
                .All(group => group.Count() == 1);
            if (unambiguous && primaryAdmins.Count > 0 &&
                primaryAdmins.Any(user => !string.IsNullOrWhiteSpace(user.Password)))
            {
                foreach (var user in primaryAdmins)
                    user.RoleId = (long)RoleEnum.PrimaryAdmin;
                await db.SaveChangesAsync(cancellationToken);
            }
            else
            {
                app.Logger.LogWarning("Primary admin role is unassigned. Check the existing SuperAdmin configuration and accounts before enabling the admin panel.");
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
