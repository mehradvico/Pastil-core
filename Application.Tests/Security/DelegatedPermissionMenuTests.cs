using System.Linq.Expressions;
using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.Accounting.PermissionSrv.Dto;
using Application.Services.Dto;
using Application.Services.PermissionSrv;
using Application.Tests.Coach;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using Xunit;

namespace Application.Tests.Security;

public class DelegatedPermissionMenuTests
{
    [Fact]
    public void Granted_pages_appear_under_their_group_without_granting_sibling_pages_or_writes()
    {
        var admin = new Role { Id = 2 };
        var rows = new PermissionRows([
            new() { Id = 1, Label = "ContentManagement", Roles = [] },
            new() { Id = 2, ParentId = 1, Area = "Admin", Controller = "Banner", Action = "Get", IsMenu = true, Roles = [admin] },
            new() { Id = 3, ParentId = 2, Area = "Admin", Controller = "Banner", Action = "Post", Roles = [] },
            new() { Id = 4, ParentId = 1, Area = "Admin", Controller = "StoryGroup", Action = "Get", IsMenu = true, Roles = [] },
            new() { Id = 5, Label = "Settings", Roles = [] },
            new() { Id = 6, ParentId = 5, Area = "Admin", Controller = "Role", Action = "Get", IsMenu = true, Roles = [admin] },
        ]);
        var context = FakeProxy<IDataBaseContext>.Create((_, _) => rows);
        var user = FakeProxy<ICurrentUserHelper>.Create((_, _) => new CurrentUserDto { RoleId = admin.Id });
        var service = new PermissionService(context.Instance, null!, user.Instance);

        var menu = Assert.IsType<BaseResultDto<List<PermissionMenuDto>>>(service.Menu());
        var group = Assert.Single(menu.Data);
        Assert.Equal("ContentManagement", group.Label);
        Assert.Equal("Banner", Assert.Single(group.Children).Controller);
        var actions = Assert.IsType<BaseResultDto<PermissionActionsDto>>(service.MyAdminActions());
        Assert.True(actions.Data.CanLoginToTarantula);
        var grant = Assert.Single(actions.Data.Items);
        Assert.Equal(("Banner", "Get"), (grant.Controller, grant.Action));
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void Tarantula_direct_login_requires_a_live_grant_and_gives_no_panel_actions(bool deleted, bool assigned, bool allowed)
    {
        var marketing = new Role { Id = 8, Label = "MarketingAdmin" };
        var rows = new PermissionRows([
            new() { Id = 15, Area = "Tarantula", Controller = "Console", Action = "Login", Deleted = deleted, Roles = assigned ? [marketing] : [] },
        ]);
        var context = FakeProxy<IDataBaseContext>.Create((_, _) => rows);
        var user = FakeProxy<ICurrentUserHelper>.Create((_, _) => new CurrentUserDto { RoleId = marketing.Id });
        var service = new PermissionService(context.Instance, null!, user.Instance);

        var actions = Assert.IsType<BaseResultDto<PermissionActionsDto>>(service.MyAdminActions()).Data;
        Assert.Equal(allowed, actions.CanLoginToTarantula);
        Assert.False(actions.IsFullAccess);
        Assert.Empty(actions.Items);
        Assert.Empty(Assert.IsType<BaseResultDto<List<PermissionMenuDto>>>(service.Menu()).Data);
    }

    private sealed class PermissionRows(IEnumerable<Permission> rows) : DbSet<Permission>, IQueryable<Permission>
    {
        private readonly IQueryable<Permission> query = rows.AsQueryable();
        public override Microsoft.EntityFrameworkCore.Metadata.IEntityType EntityType => throw new NotSupportedException();
        Expression IQueryable.Expression => query.Expression;
        Type IQueryable.ElementType => query.ElementType;
        IQueryProvider IQueryable.Provider => query.Provider;
    }
}
