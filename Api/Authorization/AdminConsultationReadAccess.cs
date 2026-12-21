using Application.Common.Security;
using Application.Services.Accounting.UserSrv.Iface;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using System.Threading.Tasks;

namespace Api.Authorization;

internal static class AdminConsultationReadAccess
{
    internal static async Task<bool> CanReadAsync(HttpContext context, IUserService users)
    {
        if (SuperAdminIdentity.IsVerified(context)) return true;
        if (!long.TryParse(context.User.FindFirst("UserId")?.Value, out var userId) || userId <= 0)
            return false;

        var token = await context.GetTokenAsync("access_token");
        if (string.IsNullOrEmpty(token)) return false;
        long? roleId = long.TryParse(context.User.FindFirst("RoleId")?.Value, out var role) ? role : null;
        return (await users.CheckUser(token, userId, "Admin", "ConsultationPurchase", "Get", roleId)).IsSuccess;
    }
}
