using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Application.Common.Analytics;

public static class PaymentAnalyticsContextCapture
{
    public static async Task<PaymentAnalyticsContext> CreateAsync(IDataBaseContext db, Payment payment, string header,
        bool authenticated, long authenticatedPayerId, DateTimeOffset now)
    {
        // Telemetry never selects the payer or target. Both come from the authenticated checkout operation.
        if (payment is null || !authenticated || authenticatedPayerId <= 0 || payment.UserId != authenticatedPayerId) return null;
        var context = PaymentAnalyticsContextRules.Parse(header, now);
        if (context is null) return null;
        var owner = payment.UserId;
        bool owned;
        if (payment.CallBackTypeLabel == "ProductOrder")
        {
            var id = payment.ProductOrderId ?? payment.CallBackId;
            if (string.IsNullOrEmpty(id) || id.Length > 450) return null;
            if (!string.IsNullOrEmpty(payment.ProductOrderId) && !string.IsNullOrEmpty(payment.CallBackId) && payment.ProductOrderId != payment.CallBackId) return null;
            // Multi-Vendor orders keep the payment/session relationship without inventing a single Vendor attribution.
            owned = await db.ProductOrders.AsNoTracking().AnyAsync(row => row.Id == id && row.UserId == owner && !row.Deleted);
        }
        else
        {
            if (string.IsNullOrEmpty(payment.CallBackId) || payment.CallBackId.Length > 19 || payment.CallBackId[0] == '0' || !long.TryParse(payment.CallBackId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0) return null;
            owned = payment.CallBackTypeLabel switch
            {
                "ClinicReserve" => await db.ClinicReserves.AsNoTracking().AnyAsync(row => row.Id == id && row.BookerId == owner && !row.IsCancel),
                "GroomerReserve" => await db.GroomerReserves.AsNoTracking().AnyAsync(row => row.Id == id && row.BookerId == owner && !row.IsCancel),
                "CoachReserve" => await db.CoachReserves.AsNoTracking().AnyAsync(row => row.Id == id && row.BookerId == owner && !row.IsCancel),
                "SchoolReserve" => await db.SchoolReserves.AsNoTracking().AnyAsync(row => row.Id == id && row.BookerId == owner && !row.IsCancel),
                "PansionReserve" => await db.PansionReserves.AsNoTracking().AnyAsync(row => row.Id == id && row.BookerId == owner && !row.IsCancel),
                _ => false,
            };
        }
        if (!owned) return null;
        return new PaymentAnalyticsContext { Payment = payment, AnonymousId = context.AnonymousId, SessionId = context.SessionId,
            Consent = context.Consent, ObservedAtUtc = context.ObservedAtUtc, CapturedAtUtc = now.UtcDateTime };
    }
}
