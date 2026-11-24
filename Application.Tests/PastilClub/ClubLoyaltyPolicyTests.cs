using Application.Services.PastilClubSrvs.LoyaltySrv;
using Application.Services.PastilClubSrvs.RewardOfferSrv;
using Entities.Entities.PastilClubField;
using Xunit;

namespace Application.Tests.PastilClub;

public class ClubLoyaltyPolicyTests
{
    [Theory]
    // Spec T1 through T9: cap, applied incentives, paid items, and earned points.
    [InlineData(1200000,120000,0,0,false,200000,"BRONZE",48000,0,0,48000,1152000,0)]
    [InlineData(5000000,500000,0,0,false,0,"SILVER",200000,0,0,0,5000000,666)]
    [InlineData(100000000,10000000,0,0,false,0,"GOLD",2000000,0,0,0,100000000,13333)]
    [InlineData(1000000,60000,0,0,false,200000,"BRONZE",30000,0,0,30000,970000,0)]
    [InlineData(150000,12000,0,0,false,0,"BRONZE",6000,0,0,0,150000,0)]
    [InlineData(1000000,100000,100000,0,false,0,"BRONZE",40000,40000,0,0,960000,0)]
    [InlineData(2000000,200000,0,0,false,30000,"BRONZE",80000,0,0,30000,1970000,197)]
    [InlineData(800000,64000,0,45000,true,0,"BRONZE",32000,0,0,0,800000,80)]
    [InlineData(1500000,120000,0,45000,true,0,"BRONZE",60000,0,45000,0,1500000,100)]
    public void Checkout_MatchesSpec(long gross,long commission,long coupon,long shipping,bool freeShipping,long credit,string tier,
        long cap,long appliedCoupon,long appliedShipping,long appliedCredit,long paid,long points)
    {
        var settings = new ClubLoyaltySettings();
        var actual = ClubLoyaltyPolicy.Compute(gross,commission,coupon,shipping,freeShipping,credit,tier,settings);
        Assert.Equal(new ClubIncentiveBreakdown(cap,appliedCoupon,appliedShipping,appliedCredit,paid,points),actual);
        Assert.True(actual.Coupon+actual.Shipping+actual.Credit+actual.Points*settings.PointValue <= actual.Cap);
    }

    [Theory]
    [InlineData(0,0,"BRONZE")]
    [InlineData(2,14999999,"BRONZE")]
    [InlineData(3,0,"SILVER")]
    [InlineData(5,14999999,"SILVER")]
    [InlineData(6,0,"GOLD")]
    [InlineData(1,15000000,"GOLD")]
    public void Tier_UsesCompletedActivity(int count,long gross,string expected) =>
        Assert.Equal(expected,ClubLoyaltyPolicy.Tier(count,gross,new ClubLoyaltySettings()));

    [Fact]
    public void ZeroCommission_AndAlreadyExhaustedBudget_DoNotAward()
    {
        var s = new ClubLoyaltySettings();
        Assert.Equal(0,ClubLoyaltyPolicy.Compute(1000000,0,100,100,true,100,"GOLD",s).Points);
        Assert.Equal(0,ClubLoyaltyPolicy.Points(1000000,40000,50000,300,s));
        Assert.Equal(20,ClubLoyaltyPolicy.Points(200000,8000,0,150,s));
        Assert.Equal(0,ClubLoyaltyPolicy.Points(199999,8000,0,150,s));
    }

    [Fact]
    public void Multiplication_DoesNotOverflowLongBeforeDivision() =>
        Assert.Equal(long.MaxValue,ClubLoyaltyPolicy.Portion(long.MaxValue,10000));

    [Fact]
    public void Settings_RejectInvalidRatesAndThresholds()
    {
        Assert.True(ClubLoyaltyPolicy.ValidSettings(new()));
        Assert.False(ClubLoyaltyPolicy.ValidSettings(new() { PointValue=0 }));
        Assert.False(ClubLoyaltyPolicy.ValidSettings(new() { GoldMinimumOrders=3 }));
        Assert.False(ClubLoyaltyPolicy.ValidSettings(new() { GoldRateBps=10001 }));
    }

    [Theory]
    [InlineData(ClubRewardExpirationTypeEnum.SixtyDays,60)]
    [InlineData(ClubRewardExpirationTypeEnum.NinetyDays,90)]
    public void RewardExpiry_UsesNewDurations(ClubRewardExpirationTypeEnum type,int days)
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(now.AddDays(days),ClubRewardExpirationResolver.Resolve(new() { ExpirationType=type },now));
    }
}
