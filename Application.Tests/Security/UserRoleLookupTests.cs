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
using Microsoft.AspNetCore.Http;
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
        var controller = new UserController(users.Instance, current.Instance, roles.Instance);

        var result = Assert.IsType<OkObjectResult>(controller.Get());
        Assert.Same(expected, result.Value);
        Assert.Empty(users.Proxy.Calls);
        Assert.Equal([nameof(IRoleService.Search)], roles.Proxy.Calls);
    }

    [Theory]
    [InlineData("roles-for-edit", "Put")]
    [InlineData("roles-for-create", "Post")]
    public void Form_role_lookup_uses_the_existing_user_write_permission(string route, string action)
    {
        var method = Assert.Single(typeof(UserController).GetMethods().Where(method =>
            method.GetCustomAttributes<HttpGetAttribute>().Any(attribute => attribute.Template == route)));
        Assert.Equal(action, method.Name);
        Assert.Empty(method.GetParameters());
    }

    [Fact]
    public async Task Delegated_admin_with_user_edit_permission_can_change_the_selected_role()
    {
        UserDto? saved = null;
        var users = FakeProxy<IUserService>.Create((method, args) => method.Name switch
        {
            nameof(IUserService.FindAsyncDto) => Task.FromResult(new BaseResultDto<UserDto>(true,
                new UserDto { Id = 25, Mobile = "09120000000", RoleId = 1 })),
            nameof(IUserService.UpdateDto) => Save((UserDto)args![0]!),
            _ => null
        });
        BaseResultDto Save(UserDto dto)
        {
            saved = dto;
            return new BaseResultDto(true);
        }
        var current = FakeProxy<ICurrentUserHelper>.Create((_, _) =>
            new CurrentUserDto { UserId = 9, RoleId = 2, IsSuperAdmin = false });
        var controller = new UserController(users.Instance, current.Instance, FakeProxy<IRoleService>.Create().Instance);
        var input = new UserDto { Id = 25, Mobile = "09120000000", RoleId = 4 };

        var result = Assert.IsType<OkObjectResult>(await controller.Put(input));

        Assert.True(Assert.IsType<BaseResultDto>(result.Value).IsSuccess);
        Assert.NotNull(saved);
        Assert.Same(input, saved);
        Assert.Equal(4, saved.RoleId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Editing_another_primary_admin_requires_a_primary_actor_and_uses_profile_only_update(bool actorIsPrimary)
    {
        const long primaryRoleId = (long)Application.Common.Enumerable.RoleEnum.PrimaryAdmin;
        var users = FakeProxy<IUserService>.Create((method, _) => method.Name switch
        {
            nameof(IUserService.FindAsyncDto) => Task.FromResult(new BaseResultDto<UserDto>(true,
                new UserDto { Id = 25, Mobile = "09120000000", RoleId = primaryRoleId })),
            nameof(IUserService.UpdatePrimaryAdminProfileAsync) => Task.FromResult(new BaseResultDto(true)),
            _ => null
        });
        var current = FakeProxy<ICurrentUserHelper>.Create((_, _) =>
            new CurrentUserDto { UserId = 9, RoleId = actorIsPrimary ? primaryRoleId : 2, IsSuperAdmin = actorIsPrimary });
        var controller = new UserController(users.Instance, current.Instance, FakeProxy<IRoleService>.Create().Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = Assert.IsType<OkObjectResult>(await controller.Put(new UserDto { Id = 25, RoleId = 2 }));

        Assert.Equal(actorIsPrimary, Assert.IsType<BaseResultDto>(result.Value).IsSuccess);
        Assert.DoesNotContain(nameof(IUserService.UpdateDto), users.Proxy.Calls);
        Assert.Equal(actorIsPrimary, users.Proxy.Calls.Contains(nameof(IUserService.UpdatePrimaryAdminProfileAsync)));
    }

    [Fact]
    public async Task Delegated_admin_with_user_create_permission_can_create_the_selected_staff_role()
    {
        UserDto? saved = null;
        var users = FakeProxy<IUserService>.Create((method, args) =>
        {
            Assert.Equal(nameof(IUserService.InsertAsyncDto), method.Name);
            saved = (UserDto)args![0]!;
            return Task.FromResult(new BaseResultDto<UserDto>(true, saved));
        });
        var current = FakeProxy<ICurrentUserHelper>.Create((_, _) =>
            new CurrentUserDto { UserId = 9, RoleId = 2, IsSuperAdmin = false });
        var controller = new UserController(users.Instance, current.Instance, FakeProxy<IRoleService>.Create().Instance);
        var input = new UserDto { Mobile = "09120000000", RoleId = 4 };

        var result = Assert.IsType<OkObjectResult>(await controller.Post(input));

        Assert.True(Assert.IsType<BaseResultDto<UserDto>>(result.Value).IsSuccess);
        Assert.NotNull(saved);
        Assert.Same(input, saved);
        Assert.Equal(4, saved.RoleId);
    }
}
