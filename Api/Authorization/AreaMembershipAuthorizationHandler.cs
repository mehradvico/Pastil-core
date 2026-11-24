using Microsoft.Extensions.Configuration;
using System;
using System.Threading.Tasks;
using System.Collections.Concurrent;
using Application.Common.Interface;
using Application.Common.Security;
using Application.Services.Dto;
using Microsoft.AspNetCore.Authorization;

namespace Api.Authorization;

public sealed class AreaMembershipRequirement : IAuthorizationRequirement
{
    public AreaMembershipRequirement(string area) => Area = area;
    public string Area { get; }
}

public static class AreaMembership
{
    public static bool IsMember(string area, CurrentUserDto user)
    {
        if (user == null)
            return false;

        if (user.RoleId == (long)Application.Common.Enumerable.RoleEnum.Admin)
            return true;

        return area?.ToLowerInvariant() switch
        {
            "seller" => user.StoreId > 0,
            "provider" => user.ProviderId > 0,
            "driver" => user.DriverId > 0,
            _ => true
        };
    }
}

/// <summary>
/// Security.Audit ثبت می‌شود (تا جریان‌های قبل از عضویت که ممکن است این ناحیه‌ها را صدا بزنند شناسایی شوند). بعد از یک دوره بدون رویداد
/// مشروع، با Security:AreaPolicyMode=Enforce (env PASTIL_AREA_POLICY_MODE) غیرعضو رد می‌شود.
/// </summary>
public sealed class AreaMembershipAuthorizationHandler : AuthorizationHandler<AreaMembershipRequirement>
{
    private static readonly ConcurrentDictionary<string, DateTime> LastAudit = new();

    private readonly ICurrentUserHelper _currentUser;
    private readonly ISecurityAudit _audit;
    private readonly IConfiguration _configuration;

    public AreaMembershipAuthorizationHandler(ICurrentUserHelper currentUser, ISecurityAudit audit, IConfiguration configuration)
    {
        _currentUser = currentUser;
        _audit = audit;
        _configuration = configuration;
    }

    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AreaMembershipRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return Task.CompletedTask;

        var user = _currentUser.CurrentUser;
        // کارمند پنل ارائه‌دهنده با هدر X-Provider-Id: عضویت و دسترسیِ دقیق همان endpoint را ProviderPanelAccessFilter (سخت‌گیرانه، رد پیش‌فرض) چک می‌کند
        if (IsProviderActingRequest(context, requirement.Area))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }
        if (AreaMembership.IsMember(requirement.Area, user))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var enforce = string.Equals(_configuration["Security:AreaPolicyMode"], "Enforce", StringComparison.OrdinalIgnoreCase);
        var key = requirement.Area + ":" + user?.UserId;
        if (!LastAudit.TryGetValue(key, out var last) || DateTime.UtcNow - last > TimeSpan.FromMinutes(10))
        {
            LastAudit[key] = DateTime.UtcNow;
            if (LastAudit.Count > 20_000)
                LastAudit.Clear();
            _audit.Observed("AreaNonMember", user?.UserId, detail: $"{requirement.Area}:{(enforce ? "denied" : "allowed_audit_mode")}");
        }

        if (!enforce || string.Equals(requirement.Area, "Provider", StringComparison.OrdinalIgnoreCase))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }

    private static bool IsProviderActingRequest(AuthorizationHandlerContext context, string area)
    {
        if (!ProviderEndpointPolicy.IsProviderArea(area))
            return false;
        var http = context.Resource switch
        {
            Microsoft.AspNetCore.Http.HttpContext h => h,
            Microsoft.AspNetCore.Mvc.Filters.AuthorizationFilterContext f => f.HttpContext,
            _ => null,
        };
        return http != null &&
            http.Request.Headers.TryGetValue(Application.Common.CurrentUser.ProviderActingContext.HeaderName, out var value) &&
            !string.IsNullOrWhiteSpace(value);
    }
}
