using System.Threading.Tasks;
using Application.Common.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Api.Authorization;

public sealed class SuperAdminRequirement : IAuthorizationRequirement { }

/// <summary>
/// نقش «ادمین اصلی» از روی کاربر و وضعیت احراز هویت نشست در دیتابیس بررسی می‌شود.
/// </summary>
public sealed class SuperAdminAuthorizationHandler : AuthorizationHandler<SuperAdminRequirement>
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public SuperAdminAuthorizationHandler(IHttpContextAccessor httpContextAccessor) => _httpContextAccessor = httpContextAccessor;

    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, SuperAdminRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated == true && SuperAdminIdentity.IsVerified(_httpContextAccessor))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}
