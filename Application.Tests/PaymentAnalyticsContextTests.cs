using System.Text.Json;
using Application.Common.Analytics;
using Entities.Entities;
using Xunit;

public class PaymentAnalyticsContextTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-27T12:00:00Z");
    private const string Anonymous = "a_0123456789abcdef0123456789abcdef";
    private const string Session = "s_abcdef0123456789abcdef0123456789";
    private static string Header(string consent = "analytics", long? observedAt = null, string anonymousId = Anonymous, string sessionId = Session)
        => JsonSerializer.Serialize(new { v = 1, anonymousId, sessionId, consent, observedAt = observedAt ?? Now.ToUnixTimeMilliseconds() });

    [Fact] public void Only_current_opaque_context_with_analytics_or_full_consent_is_accepted()
    {
        var analytics = PaymentAnalyticsContextRules.Parse(Header(), Now);
        Assert.NotNull(analytics); Assert.Equal((byte)2, analytics.Consent); Assert.Equal(Anonymous, analytics.AnonymousId); Assert.Equal(Session, analytics.SessionId);
        Assert.Equal((byte)3, PaymentAnalyticsContextRules.Parse(Header("full"), Now)?.Consent);
        foreach (var consent in new[] { "none", "anonymous", "FULL", "unknown" }) Assert.Null(PaymentAnalyticsContextRules.Parse(Header(consent), Now));
        Assert.NotNull(PaymentAnalyticsContextRules.Parse(Header(observedAt: Now.AddMinutes(-30).ToUnixTimeMilliseconds()), Now));
        Assert.Null(PaymentAnalyticsContextRules.Parse(Header(observedAt: Now.AddMinutes(-30).AddMilliseconds(-1).ToUnixTimeMilliseconds()), Now));
        Assert.NotNull(PaymentAnalyticsContextRules.Parse(Header(observedAt: Now.AddSeconds(60).ToUnixTimeMilliseconds()), Now));
        Assert.Null(PaymentAnalyticsContextRules.Parse(Header(observedAt: Now.AddSeconds(61).ToUnixTimeMilliseconds()), Now));
    }
    [Fact] public void Contact_text_arbitrary_ids_duplicate_keys_unknown_fields_and_control_characters_are_rejected()
    {
        foreach (var value in new[] { "a_person@example.com", "09121234567", "a_00000000000000000000000000000000", "a_0123456789ABCDEF0123456789ABCDEF", "a_123", Session })
            Assert.Null(PaymentAnalyticsContextRules.Parse(Header(anonymousId: value), Now));
        Assert.Null(PaymentAnalyticsContextRules.Parse(Header().Replace("\"v\":1", "\"v\":1,\"v\":1"), Now));
        Assert.Null(PaymentAnalyticsContextRules.Parse(Header().Replace("\"v\":1", "\"v\":1,\"userId\":7"), Now));
        Assert.Null(PaymentAnalyticsContextRules.Parse(Header() + "\r\nAuthorization: secret", Now));
        Assert.Null(PaymentAnalyticsContextRules.Parse(new string(' ', 513), Now));
        Assert.Null(PaymentAnalyticsContextRules.Parse("[]", Now));
        Assert.Null(PaymentAnalyticsContextRules.Parse(Header().Replace("\"v\":1", "\"v\":\"1\""), Now));
    }
    [Fact] public async Task Missing_auth_wrong_payer_unsupported_target_and_invalid_context_never_touch_the_database()
    {
        var payment = new Payment { UserId = 7, CallBackTypeLabel = "ProductOrder", ProductOrderId = "order" };
        Assert.Null(await PaymentAnalyticsContextCapture.CreateAsync(null!, payment, Header(), false, 7, Now));
        Assert.Null(await PaymentAnalyticsContextCapture.CreateAsync(null!, payment, Header(), true, 8, Now));
        Assert.Null(await PaymentAnalyticsContextCapture.CreateAsync(null!, payment, Header("anonymous"), true, 7, Now));
        payment.CallBackTypeLabel = "Wallet"; payment.CallBackId = "1";
        Assert.Null(await PaymentAnalyticsContextCapture.CreateAsync(null!, payment, Header(), true, 7, Now));
        payment.CallBackTypeLabel = "ClinicReserve"; payment.CallBackId = "01";
        Assert.Null(await PaymentAnalyticsContextCapture.CreateAsync(null!, payment, Header(), true, 7, Now));
        payment.CallBackTypeLabel = "ProductOrder"; payment.CallBackId = "other-order";
        Assert.Null(await PaymentAnalyticsContextCapture.CreateAsync(null!, payment, Header(), true, 7, Now));
    }
}
