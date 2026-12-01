using Application.Common.Analytics;
using Entities.Entities;
using Xunit;
public class PaymentAnalyticsReceiptTests
{
    private static readonly DateTimeOffset Now=DateTimeOffset.Parse("2026-11-27T12:00:00Z");
    private static Payment Paid(string kind="ProductOrder")=>new(){Id=17,UserId=9,IsSuccess=true,GatewayStatus="APPLIED",AppliedDate=Now.UtcDateTime,CallBackTypeLabel=kind};
    [Fact] public void Receipt_needs_the_authenticated_owner_and_durable_non_test_application()
    {
        var valid=PaymentAnalyticsReceiptRules.Create(Paid(),9,Now);Assert.NotNull(valid);Assert.Equal("17",valid.PaymentId);Assert.Equal("purchase",valid.Type);
        foreach(var kind in new[]{"ClinicReserve","GroomerReserve","CoachReserve","SchoolReserve","PansionReserve"})Assert.Equal("booking_paid",PaymentAnalyticsReceiptRules.Create(Paid(kind),9,Now)?.Type);
        Assert.Null(PaymentAnalyticsReceiptRules.Create(Paid(),0,Now));Assert.Null(PaymentAnalyticsReceiptRules.Create(Paid(),10,Now));
        foreach(var kind in new[]{"Wallet","PastilAI","Trip","Cargo","ConsultationPurchase"})Assert.Null(PaymentAnalyticsReceiptRules.Create(Paid(kind),9,Now));
        var payment=Paid();payment.GatewayStatus="TEST_APPLIED";Assert.Null(PaymentAnalyticsReceiptRules.Create(payment,9,Now));payment.GatewayStatus="VERIFYING";Assert.Null(PaymentAnalyticsReceiptRules.Create(payment,9,Now));
        payment=Paid();payment.IsSuccess=false;Assert.Null(PaymentAnalyticsReceiptRules.Create(payment,9,Now));payment=Paid();payment.AppliedDate=null;Assert.Null(PaymentAnalyticsReceiptRules.Create(payment,9,Now));
        payment=Paid();payment.AppliedDate=Now.UtcDateTime.AddHours(-25);Assert.Null(PaymentAnalyticsReceiptRules.Create(payment,9,Now));
    }
    [Fact] public void Locators_are_canonical_bounded_public_identifiers_not_account_or_query_claims()
    {
        Assert.Equal("9223372036854775807",PaymentAnalyticsReceiptRules.CanonicalPaymentId("9223372036854775807"));
        foreach(var value in new[]{"0","01","+17","17 ","9223372036854775808","17;DROP","person@example.com"})Assert.Null(PaymentAnalyticsReceiptRules.CanonicalPaymentId(value));
        Assert.True(PaymentAnalyticsReceiptRules.ValidPaymentCode("ORD-20261127-1234"));Assert.False(PaymentAnalyticsReceiptRules.ValidPaymentCode("person@example.com"));
    }
}
