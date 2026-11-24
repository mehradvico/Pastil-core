using Application.Common.Enumerable;
using Application.Services.Dto;
using Application.Services.Order.MerchantSrv;
using Xunit;

namespace Application.Tests.Payment;

public class MerchantGatewayRulesTests
{
    [Fact]
    public void MainAdmin_GetsZarinPalAndTestGateway_EvenThoughRoleLabelIsMainAdmin()
    {
        var mainAdmin = new CurrentUserDto { UserId = 1, RoleId = 2, RoleEnum = "main-admin", IsSuperAdmin = true };

        Assert.True(MerchantGatewayRules.IsMainAdmin(mainAdmin));
        var allowed = MerchantGatewayRules.AllowedBankIds(mainAdmin);
        Assert.Contains((long)MerchantEnum.zarinpal, allowed);
        Assert.Contains((long)MerchantEnum.pastilTest, allowed);
        Assert.Contains((long)MerchantEnum.parsian, allowed);
        Assert.Equal(3, allowed.Count);
    }

    [Fact]
    public void ManagerRole_WithoutSuperAdminIdentity_GetsPublicGateways()
    {
        // نقش «مدیر» (RoleId = 2) بدون هویت ادمین اصلی درگاه تستی را نمی‌گیرد
        var manager = new CurrentUserDto { UserId = 8, RoleId = 2, RoleEnum = "main-admin", IsSuperAdmin = false };

        Assert.False(MerchantGatewayRules.IsMainAdmin(manager));
        Assert.Equal(new[] { (long)MerchantEnum.zarinpal, (long)MerchantEnum.parsian }, MerchantGatewayRules.AllowedBankIds(manager));
    }

    [Theory]
    [InlineData(1L, "Customer")]
    [InlineData(3L, "Provider")]
    [InlineData(4L, "Operator")]
    [InlineData(5L, "Store")]
    [InlineData(6L, "Content-manager")]
    [InlineData(7L, "seo-agent")]
    public void OtherRoles_GetPublicGateways(long roleId, string label)
    {
        var user = new CurrentUserDto { UserId = 9, RoleId = roleId, RoleEnum = label };

        Assert.False(MerchantGatewayRules.IsMainAdmin(user));
        Assert.Equal(new[] { (long)MerchantEnum.zarinpal, (long)MerchantEnum.parsian }, MerchantGatewayRules.AllowedBankIds(user));
    }

    [Fact]
    public void Guest_GetsPublicGateways()
    {
        Assert.Equal(new[] { (long)MerchantEnum.zarinpal, (long)MerchantEnum.parsian }, MerchantGatewayRules.AllowedBankIds(null));
    }
}
