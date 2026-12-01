using System;
using System.Linq;
using Application.Common.Analytics;
using Entities.Entities;
using Xunit;
public sealed class PaymentAnalyticsCanonicalReceiptTests
{
    private static readonly DateTime At=new(2026,11,27,12,0,0,DateTimeKind.Utc);
    private static Payment Paid(long id,string kind="ClinicReserve",string target="41")=>new()
        {Id=id,UserId=9,IsSuccess=true,GatewayStatus="APPLIED",AppliedDate=At,CallBackTypeLabel=kind,
            CallBackId=target,ProductOrderId=kind=="ProductOrder"?target:null};
    private static long First(Payment target,params Payment[] rows)=>PaymentAnalyticsCanonicalReceiptRules
        .CanonicalCandidates(rows.AsQueryable(),target,9).Select(row=>row.Id).FirstOrDefault();
    [Fact] public void Later_reserve_debt_payment_does_not_become_another_booking_conversion()
    {
        var first=Paid(10);first.AppliedDate=At.AddDays(-3);var debt=Paid(20);
        Assert.Equal(10,First(debt,debt,first));
        Assert.Null(PaymentAnalyticsReceiptRules.Create(first,9,new DateTimeOffset(At)));
        Assert.NotNull(PaymentAnalyticsReceiptRules.Create(debt,9,new DateTimeOffset(At)));
        // The controller's canonical-id check rejects debt even when its otherwise-valid 24h receipt would pass.
        Assert.NotEqual(debt.Id,First(debt,debt,first));
    }
    [Fact] public void Equal_application_times_use_payment_id_as_stable_tie_breaker()
    {var first=Paid(10);var second=Paid(20);Assert.Equal(10,First(second,second,first));}
    [Fact] public void Same_numeric_reserve_id_in_a_different_kind_or_payer_is_a_different_target()
    {
        var target=Paid(20);var otherKind=Paid(1,"CoachReserve");otherKind.AppliedDate=At.AddDays(-1);
        var foreign=Paid(2);foreign.UserId=8;foreign.AppliedDate=At.AddDays(-1);
        Assert.Equal(20,First(target,otherKind,foreign,target));
    }
    [Fact] public void Order_canonicalization_uses_actual_order_id_and_not_unrelated_callback_ids()
    {
        var target=Paid(20,"ProductOrder","order-a");var first=Paid(10,"ProductOrder","order-a");first.AppliedDate=At.AddHours(-1);
        var other=Paid(1,"ProductOrder","order-b");other.AppliedDate=At.AddDays(-1);
        Assert.Equal(10,First(target,other,target,first));
    }
    [Fact] public void Test_failed_and_unapplied_attempts_cannot_suppress_the_real_first_receipt()
    {
        var target=Paid(20);var test=Paid(1);test.GatewayStatus="TEST_APPLIED";var failed=Paid(2);failed.IsSuccess=false;
        var pending=Paid(3);pending.AppliedDate=null;Assert.Equal(20,First(target,test,failed,pending,target));
    }
    [Fact] public void Unsupported_malformed_or_ambiguous_targets_fail_closed()
    {
        Assert.False(PaymentAnalyticsCanonicalReceiptRules.SupportedTarget(Paid(1,"Wallet")));
        Assert.False(PaymentAnalyticsCanonicalReceiptRules.SupportedTarget(Paid(1,"ClinicReserve","041")));
        var missing=Paid(1,"ProductOrder");missing.ProductOrderId=null;Assert.False(PaymentAnalyticsCanonicalReceiptRules.SupportedTarget(missing));
        var ambiguous=Paid(1);ambiguous.ProductOrderId="order-a";Assert.False(PaymentAnalyticsCanonicalReceiptRules.SupportedTarget(ambiguous));
        var wrongPayer=Paid(1);wrongPayer.UserId=8;Assert.Equal(0,First(wrongPayer,wrongPayer));
    }
}
