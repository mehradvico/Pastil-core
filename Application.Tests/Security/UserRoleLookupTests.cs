using System.Reflection;
using Api.Areas.Admin.Controllers;
using Api.Authorization;
using Application.Common.Dto.Input;
using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.Accounting.RoleSrv.Iface;
using Application.Services.Accounting.UserSrv.Iface;
using Application.Services.Dto;
using Application.Tests.Coach;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Application.Tests.Security;

public class UserRoleLookupTests
{
    [Fact]
    public void Role_lookup_uses_the_existing_user_get_permission_and_admin_area_policy()
    {
        var type = typeof(UserController);
        var lookup = Assert.Single(type.GetMethods().Where(method =>
            method.GetCustomAttributes<HttpGetAttribute>().Any(route => route.Template == "roles")));
        Assert.Equal("Get", lookup.Name);
        Assert.Empty(lookup.GetParameters());

        var controller = new ControllerModel(type.GetTypeInfo(), type.GetCustomAttributes().Cast<object>().ToList());
        controller.RouteValues["area"] = "Admin";
        controller.RouteValues["controller"] = "User";
        var application = new ApplicationModel();
        application.Controllers.Add(controller);
        new AdminAreaAuthorizationConvention().Apply(application);

        var filter = Assert.Single(controller.Filters.OfType<AuthorizeFilter>());
        Assert.Equal(PolicyNames.AdminArea, Assert.Single(filter.AuthorizeData).Policy);
    }

    [Fact]
    public void Delegated_admin_can_get_role_names_without_calling_role_management()
    {
        var expected = new BaseSearchDto<RoleDto> { List = [new RoleDto { Id = 1, Name = "کاربر", Label = "Customer" }] };
        var roles = FakeProxy<IRoleService>.Create((method, args) =>
        {
            Assert.Equal(nameof(IRoleService.Search), method.Name);
            Assert.Equal(1000, Assert.IsType<BaseInputDto>(args![0]).PageSize);
            return expected;
        });
        var current = FakeProxy<ICurrentUserHelper>.Create((_, _) => new CurrentUserDto { UserId = 9, RoleId = 2, IsSuperAdmin = false });
        var users = FakeProxy<IUserService>.Create();
        var controller = new UserController(users.Instance, current.Instance,
            new ConfigurationBuilder().Build(), roles.Instance);

        var result = Assert.IsType<OkObjectResult>(controller.Get());
        Assert.Same(expected, result.Value);
        Assert.Empty(users.Proxy.Calls);
        Assert.Equal([nameof(IRoleService.Search)], roles.Proxy.Calls);
    }
}
