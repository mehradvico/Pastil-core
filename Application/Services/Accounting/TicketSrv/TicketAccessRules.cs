using Entities.Entities.Security;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.Accounting.TicketSrv
{
    /// <summary>
    /// قاعده‌ی دسترسی ادمین‌ها به تیکت‌های پشتیبانی (محرمانه): «ادمین اصلی» (SuperAdminIdentity) همه‌ی تیکت‌ها را می‌بیند؛
    /// جزئیات گفتگو برای ادمین‌های تفویض‌شده به تیکت‌های واگذارشده به خودشان محدود است.
    /// </summary>
    public static class TicketAccessRules
    {
        public static bool CanAdminAccess(bool isSuperAdmin, long? ticketAdminId, long? currentUserId) =>
            isSuperAdmin ||
            (ticketAdminId.HasValue && currentUserId.HasValue && ticketAdminId.Value == currentUserId.Value);

        public static bool IsQueueClaimAction(string controller, string action) =>
            string.Equals(controller, "TicketAdmin", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(action, "Take", StringComparison.OrdinalIgnoreCase);

        public static bool CanClaimQueue(IEnumerable<Permission> permissions)
        {
            if (permissions == null) return false;

            bool HasGrant(string controller, string action) => permissions.Any(permission =>
                !permission.Deleted &&
                string.Equals(permission.Area, "Admin", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(permission.Controller, controller, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(permission.Action, action, StringComparison.OrdinalIgnoreCase));

            return HasGrant("TicketAdmin", "Take") ||
                ((HasGrant("Ticket", "Get") || HasGrant("TicketAdmin", "Get")) && HasGrant("TicketMessage", "Post"));
        }
    }
}
