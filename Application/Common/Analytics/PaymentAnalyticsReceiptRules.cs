using Entities.Entities;
using System;
using System.Globalization;

namespace Application.Common.Analytics;

public sealed record PaymentAnalyticsReceipt(string PaymentId, string Type, string PaidAt);
public static class PaymentAnalyticsReceiptRules
{
    public static string CanonicalPaymentId(string value)
    {
        if(string.IsNullOrEmpty(value)||value.Length>19||value[0]=='0')return null;
        foreach(var character in value)if(character<'0'||character>'9')return null;
        return long.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var id)&&id>0?value:null;
    }
    public static bool ValidPaymentCode(string value)
    {
        if(string.IsNullOrEmpty(value)||value.Length<8||value.Length>40)return false;
        foreach(var c in value)if(!(c>='A'&&c<='Z'||c>='a'&&c<='z'||c>='0'&&c<='9'||c=='-'))return false;
        return true;
    }
    public static PaymentAnalyticsReceipt Create(Payment payment,long authenticatedUserId,DateTimeOffset now)
    {
        if(payment is null||authenticatedUserId<=0||payment.UserId!=authenticatedUserId||payment.IsSuccess!=true||payment.GatewayStatus!="APPLIED"||!payment.AppliedDate.HasValue||payment.Id<=0)return null;
        var at=DateTime.SpecifyKind(payment.AppliedDate.Value,DateTimeKind.Utc);
        // Old bookmarked callbacks are not a new conversion. This is a browser observation of a recent settled payment.
        if(at<now.UtcDateTime.AddHours(-24)||at>now.UtcDateTime.AddSeconds(60))return null;
        var kind=payment.CallBackTypeLabel switch {"ProductOrder"=>"purchase","ClinicReserve" or "GroomerReserve" or "CoachReserve" or "SchoolReserve" or "PansionReserve"=>"booking_paid",_=>null};
        return kind is null?null:new(payment.Id.ToString(CultureInfo.InvariantCulture),kind,at.ToString("O",CultureInfo.InvariantCulture));
    }
}
