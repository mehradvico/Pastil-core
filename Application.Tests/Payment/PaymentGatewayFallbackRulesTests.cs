using Application.Common.Enumerable;
using Application.Services.Order.MerchantSrv;
using Application.Services.Order.PaymentGatewaySrv.Dto;
using Xunit;

namespace Application.Tests.Payment;

public class PaymentGatewayFallbackRulesTests
{
    [Theory]
    [InlineData(MerchantEnum.parsian, 10000, false, true, true)]
    [InlineData(MerchantEnum.parsian, 50000, false, true, true)]
    [InlineData(MerchantEnum.parsian, 9999, false, true, false)]
    [InlineData(MerchantEnum.parsian, 100, false, true, false)]
    [InlineData(MerchantEnum.parsian, 50000, false, false, false)]
    [InlineData(MerchantEnum.parsian, 50000, true, true, false)]
    [InlineData(MerchantEnum.zarinpal, 50000, false, true, false)]
    [InlineData(MerchantEnum.pastilTest, 50000, false, true, false)]
    public void Fallback_OnlyForUnavailableParsianStart_WithinFallbackAmountLimit(
        MerchantEnum bank, double amount, bool success, bool unavailable, bool expected)
    {
        var result = new GatewayStartResultDto { IsSuccess = success, IsUnavailable = unavailable };

        Assert.Equal(expected, MerchantGatewayRules.ShouldFallbackToZarinpal((long)bank, amount, result));
    }
}
