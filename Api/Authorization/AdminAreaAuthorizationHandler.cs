using Application.Common.Security;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;

namespace Api.Authorization;

public sealed class AdminAreaRequirement : IAuthorizationRequirement { }

public sealed class AdminAreaAuthorizationHandler : AuthorizationHandler<AdminAreaRequirement>
{
    public const string PermissionVerifiedItemKey = SuperAdminIdentity.AdminAreaPermissionItemKey;

    private readonly IHttpContextAccessor _httpContextAccessor;

    public AdminAreaAuthorizationHandler(IHttpContextAccessor httpContextAccessor) => _httpContextAccessor = httpContextAccessor;

    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminAreaRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Task.CompletedTask;

        var items = _httpContextAccessor.HttpContext?.Items;
        if (items != null && items.TryGetValue(PermissionVerifiedItemKey, out var verified) && verified is true)
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}
