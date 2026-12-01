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
            long? tokenRoleId = long.TryParse(context.Principal.FindFirst("RoleId")?.Value, out var roleId) ? roleId : null;
            var (userCheck, isSuperAdmin) = await userService.CheckUserWithIdentityAsync(token.UnsafeToString(), userId,
                area, route["controller"] as string, route["action"] as string, tokenRoleId);
            if (!userCheck.IsSuccess)
            {
                context.NoResult();
                context.HttpContext.Items[typeof(SessionError)] = userCheck as SessionError ?? new SessionError(SessionError.Token);
                return;
            }

            // ادمین اصلی فقط از همین‌جا (بعد از تطبیق با رکورد دیتابیس، نه فقط claim توکن) نشانه می‌گیرد؛ policyهای «AdminArea» و
            // «SuperAdminOnly» و فیلتر Hangfire به همین نشانه (fail-closed) تکیه می‌کنند و کلاینت نمی‌تواند آن را جعل کند.
            if (isSuperAdmin)
            {
                context.HttpContext.Items[SuperAdminIdentity.VerifiedItemKey] = true;
                return;
            }

            // هر نقش دیگری (از جمله «مدیر») روی ناحیه‌ی Admin فقط وقتی به اینجا می‌رسد که CheckUser مجوز RolePermission همین
            // controller/action را تأیید کرده باشد؛ policy «AdminArea» به همین نشانه (fail-closed) تکیه می‌کند.
            if (string.Equals(area, "admin", System.StringComparison.OrdinalIgnoreCase))
                context.HttpContext.Items["Pastil.AdminAreaPermissionVerified"] = true;
        }
    }
}
