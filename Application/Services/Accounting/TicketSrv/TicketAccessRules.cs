using Entities.Entities.Security;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.Accounting.TicketSrv
{
    public static class TicketAccessRules
    {
        public static bool CanManageTicket(bool isSuperAdmin, long? ticketAdminId, long? currentUserId) =>
            isSuperAdmin ||
            (ticketAdminId.HasValue && currentUserId.HasValue && ticketAdminId.Value == currentUserId.Value);

        public static bool CanClaimQueue(IEnumerable<Permission> permissions)
        {
            if (permissions == null) return false;

            bool HasGrant(string controller, string action) => permissions.Any(permission =>
                !permission.Deleted &&
                string.Equals(permission.Area, "Admin", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(permission.Controller, controller, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(permission.Action, action, StringComparison.OrdinalIgnoreCase));

            return HasGrant("TicketAdmin", "Take");
        }

        public static bool IsSharedSupportPermission(Permission permission) =>
            !permission.Deleted && permission.Area == "Admin" &&
            (permission.Controller == "Ticket" && permission.Action == "Get" ||
             permission.Controller == "TicketAdmin" && (permission.Action == "Get" || permission.Action == "Take") ||
             permission.Controller == "TicketMessage" &&
                (permission.Action == "Get" || permission.Action == "Post" || permission.Action == "Put"));
    }
}
