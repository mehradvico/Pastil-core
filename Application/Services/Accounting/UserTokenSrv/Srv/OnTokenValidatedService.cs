using Application.Common.Dto.Result;
using Application.Common.Helpers;
using Application.Common.Interface;
using Application.Common.Security;
using Application.Services.Accounting.RoleSrv.Iface;
using Application.Services.Accounting.UserSrv.Iface;
using Application.Services.Accounting.UserTokenSrv.Iface;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.JsonWebTokens;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;


namespace Application.Services.Accounting.UserTokenSrv.Srv
{
    public class OnTokenValidatedService : IOnTokenValidatedService
    {
        private readonly IUserService userService;

        public OnTokenValidatedService(IUserService userService)
        {
            this.userService = userService;
        }

        public async Task Execute(TokenValidatedContext context)
        {

            if (context.SecurityToken is not JsonWebToken token ||
                !long.TryParse(context.Principal?.FindFirst("UserId")?.Value, out var userId) || userId <= 0)
            {
                context.NoResult();
                context.HttpContext.Items[typeof(SessionError)] = new SessionError(SessionError.Token);
                return;
            }

            var route = context.HttpContext.Request.RouteValues;
            var area = route["area"] as string;
            var controller = route["controller"] as string;
            var action = route["action"] as string;
            var path = context.HttpContext.Request.Path;
            if (string.IsNullOrEmpty(area))
            {
                if (path.StartsWithSegments(AdminCompanionPermissions.DashboardPath))
                    (area, controller, action) = ("Admin", AdminCompanionPermissions.DashboardController, "Access");
                else if (path.StartsWithSegments(AdminCompanionPermissions.NoticePath))
                    (area, controller, action) = ("Admin", AdminCompanionPermissions.NoticeController, "Connect");
                else if (string.Equals(controller, AdminCompanionPermissions.PictureController, System.StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(action, "Put", System.StringComparison.OrdinalIgnoreCase) &&
                    HttpMethods.IsPut(context.HttpContext.Request.Method))
                    area = "Admin";
            }
            long? tokenRoleId = long.TryParse(context.Principal.FindFirst("RoleId")?.Value, out var roleId) ? roleId : null;
            var (userCheck, isSuperAdmin) = await userService.CheckUserWithIdentityAsync(token.UnsafeToString(), userId,
                area, controller, action, tokenRoleId);
            if (!userCheck.IsSuccess)
            {
                context.NoResult();
                context.HttpContext.Items[typeof(SessionError)] = userCheck as SessionError ?? new SessionError(SessionError.Token);
                return;
            }

            if (isSuperAdmin)
                context.HttpContext.Items[SuperAdminIdentity.VerifiedItemKey] = true;

            if (string.Equals(area, "admin", System.StringComparison.OrdinalIgnoreCase))
                context.HttpContext.Items[SuperAdminIdentity.AdminAreaPermissionItemKey] = true;
        }
    }
}
