using Entities.Entities;
using System;
using System.Linq;
namespace Application.Common.Analytics;
/// <summary>Matches the financial conversion's earliest APPLIED payment per same-payer actual target.</summary>
public static class PaymentAnalyticsCanonicalReceiptRules
{
    public static bool SupportedTarget(Payment target)
    {
        if(target is null)return false;
        if(target.CallBackTypeLabel=="ProductOrder")return !string.IsNullOrWhiteSpace(target.ProductOrderId);
        return string.IsNullOrEmpty(target.ProductOrderId)
            && (target.CallBackTypeLabel is "ClinicReserve" or "GroomerReserve" or "CoachReserve" or "SchoolReserve" or "PansionReserve")
            && PaymentAnalyticsReceiptRules.CanonicalPaymentId(target.CallBackId) is not null;
    }

    public static IQueryable<Payment> CanonicalCandidates(IQueryable<Payment> payments,Payment target,long authenticatedPayer)
    {
        if(payments is null)throw new ArgumentNullException(nameof(payments));
        var candidates=payments.Where(payment=>payment.UserId==authenticatedPayer&&payment.IsSuccess==true
            && payment.GatewayStatus=="APPLIED"&&payment.AppliedDate!=null);
        if(authenticatedPayer<=0||target is null||target.UserId!=authenticatedPayer||!SupportedTarget(target))
            candidates=candidates.Where(payment=>false);
        else if(target.CallBackTypeLabel=="ProductOrder")
        {
            var orderId=target.ProductOrderId;
            // Shop finance keys on ProductOrderId even if an older applied row has a legacy callback label.
            candidates=candidates.Where(payment=>payment.ProductOrderId==orderId);
        }
        else
        {
            var callbackType=target.CallBackTypeLabel;var callbackId=target.CallBackId;
            candidates=candidates.Where(payment=>payment.CallBackTypeLabel==callbackType&&payment.CallBackId==callbackId);
        }
        // Do NOT apply the 24-hour browser window here: an old first receipt must suppress a new debt receipt.
        return candidates.OrderBy(payment=>payment.AppliedDate).ThenBy(payment=>payment.Id);
    }
}
