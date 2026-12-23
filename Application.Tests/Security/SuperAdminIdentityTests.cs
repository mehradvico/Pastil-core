using Application.Common.Enumerable;
using Application.Common.Security;
using Entities.Entities.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Application.Tests.Security;

public class SuperAdminIdentityTests
{
    [Theory]
    [InlineData(RoleEnum.PrimaryAdmin, false, false, true)]
    [InlineData(RoleEnum.PrimaryAdmin, true, false, false)]
    [InlineData(RoleEnum.PrimaryAdmin, false, true, false)]
    [InlineData(RoleEnum.Admin, false, false, false)]
    [InlineData(RoleEnum.Customer, false, false, false)]
    public void Identity_uses_the_active_users_persisted_role(
        RoleEnum role, bool deleted, bool locked, bool expected)
    {
        var user = new User { RoleId = (long)role, Deleted = deleted, Locked = locked };
        Assert.Equal(expected, SuperAdminIdentity.Matches(user));
    }

    [Fact]
    public void Legacy_bootstrap_normalizes_and_deduplicates_mobiles()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [SuperAdminIdentity.MobileConfigKey] = "+98 912 000 0001",
            [SuperAdminIdentity.AdditionalMobilesConfigKey] = "09120000001,00989120000002"
        }).Build();

        Assert.Equal(new[] { "09120000001", "09120000002" }, SuperAdminIdentity.ConfiguredMobiles(configuration));
    }

    [Fact]
    public void Verified_item_requires_the_server_boolean_marker()
    {
        var http = new DefaultHttpContext();
        Assert.False(SuperAdminIdentity.IsVerified(http));
        http.Items[SuperAdminIdentity.VerifiedItemKey] = "true";
        Assert.False(SuperAdminIdentity.IsVerified(http));
        http.Items[SuperAdminIdentity.VerifiedItemKey] = true;
        Assert.True(SuperAdminIdentity.IsVerified(http));
    }
}
