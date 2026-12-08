using Application.Common.Analytics;
using System.Threading;
using System;
using System.Globalization;
using Application.Common.Interface;
using Application.Services.Order.PaymentSrv.Iface;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Order.PaymentSrv;

public sealed class PaymentAnalyticsReceiptService(IDataBaseContext db) : IPaymentAnalyticsReceiptService
{
    public async Task<PaymentAnalyticsReceipt> FindAsync(long owner, long? paymentId, string paymentCode, CancellationToken ct)
    {
        var rows = db.Payments.AsNoTracking().Where(payment => payment.UserId == owner &&
            payment.IsSuccess == true && payment.GatewayStatus == "APPLIED" && payment.AppliedDate != null);
        rows = paymentId.HasValue
            ? rows.Where(payment => payment.Id == paymentId.Value)
            : rows.Where(payment => payment.PaymentCode == paymentCode);

        var matches = await rows.Take(2).Select(payment => new
        {
            payment.Id, payment.UserId, payment.IsSuccess, payment.GatewayStatus, payment.AppliedDate,
            payment.CallBackTypeLabel, payment.ProductOrderId, payment.CallBackId
        }).ToListAsync(ct);
        if (matches.Count != 1)
            return null;

        var row = matches[0];
        var receiptPayment = new global::Entities.Entities.Payment
        {
            Id = row.Id, UserId = row.UserId, IsSuccess = row.IsSuccess, GatewayStatus = row.GatewayStatus,
            AppliedDate = row.AppliedDate, CallBackTypeLabel = row.CallBackTypeLabel,
            ProductOrderId = row.ProductOrderId, CallBackId = row.CallBackId
        };
        if (!PaymentAnalyticsCanonicalReceiptRules.SupportedTarget(receiptPayment))
            return null;

        var reserveId = long.TryParse(row.CallBackId, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedReserve)
            ? parsedReserve : 0;
        var ownsActualTarget = row.CallBackTypeLabel switch
        {
            "ProductOrder" => await db.ProductOrders.AsNoTracking().AnyAsync(order => order.Id == row.ProductOrderId && order.UserId == owner, ct),
            "ClinicReserve" => await db.ClinicReserves.AsNoTracking().AnyAsync(reserve => reserve.Id == reserveId && reserve.BookerId == owner, ct),
            "GroomerReserve" => await db.GroomerReserves.AsNoTracking().AnyAsync(reserve => reserve.Id == reserveId && reserve.BookerId == owner, ct),
            "CoachReserve" => await db.CoachReserves.AsNoTracking().AnyAsync(reserve => reserve.Id == reserveId && reserve.BookerId == owner, ct),
            "SchoolReserve" => await db.SchoolReserves.AsNoTracking().AnyAsync(reserve => reserve.Id == reserveId && reserve.BookerId == owner, ct),
            "PansionReserve" => await db.PansionReserves.AsNoTracking().AnyAsync(reserve => reserve.Id == reserveId && reserve.BookerId == owner, ct),
            _ => false
        };
        if (!ownsActualTarget)
            return null;

        var canonical = await PaymentAnalyticsCanonicalReceiptRules.CanonicalCandidates(db.Payments.AsNoTracking(), receiptPayment, owner)
            .Select(candidate => candidate.Id).FirstOrDefaultAsync(ct);
        return canonical == receiptPayment.Id ? PaymentAnalyticsReceiptRules.Create(receiptPayment, owner, DateTimeOffset.UtcNow) : null;
    }
}
