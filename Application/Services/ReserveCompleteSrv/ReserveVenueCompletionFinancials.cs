using Application.Common.Interface;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ReserveCompleteSrv;

public sealed class ReservePerformedPackageQuantity
{
    public long PackageId { get; set; }
    public int Quantity { get; set; }
}

internal static class ReserveVenueCompletionFinancials
{
    internal static async Task<string> PrepareAsync(IDataBaseContext db, string kind, long reserveId,
        double bookedPrice, double onlineAmount, ReserveCompleteDto input)
    {
        var quantities = input.PackageQuantities ?? Array.Empty<ReservePerformedPackageQuantity>();
        if (quantities.Length > 100 || quantities.Any(x => x == null || x.PackageId <= 0 || x.Quantity is < 1 or > 1000) ||
            quantities.Select(x => x.PackageId).Distinct().Count() != quantities.Length)
            return "برای هر پکیج یک تعداد صحیح بین ۱ تا ۱۰۰۰ وارد کنید.";

        var invoiceFiles = await db.ReserveInvoices.AsNoTracking()
            .Where(x => x.Kind == kind && x.ReserveId == reserveId)
            .Select(x => new { x.FinalAmount, x.FinancialsConfirmedAt, x.IsAdditional, x.ParentInvoiceId })
            .ToListAsync();
        var invoices = invoiceFiles.Where(x => !x.ParentInvoiceId.HasValue).ToArray();
        var useInvoices = input.UseConfirmedInvoices || invoiceFiles.Any(x => x.IsAdditional);
        if (useInvoices && (invoices.Length == 0 || invoices.Any(x => !x.FinalAmount.HasValue || !x.FinancialsConfirmedAt.HasValue)))
            return "مبلغ همهٔ فاکتورها را تأیید کنید یا سند اضافه را بردارید.";
        var extra = 0d;
        if (quantities.Length > 0)
        {
            var ids = quantities.Select(x => x.PackageId).ToArray();
            if (kind == "clinic")
            {
                var items = await db.ClinicReserveItems.AsTracking().Where(x => x.ClinicReserveId == reserveId &&
                    x.Status != 3 && ids.Contains(x.ClinicServicePackageId)).ToDictionaryAsync(x => x.ClinicServicePackageId);
                if (items.Count != quantities.Length)
                    return "پکیج انتخاب‌شده در ردیف‌های فعال این رزرو نیست.";
                foreach (var entry in quantities)
                {
                    var item = items[entry.PackageId];
                    item.PerformedQuantity = entry.Quantity;
                    extra += (entry.Quantity - 1) * item.PackagePrice;
                }
            }
            else
            {
                var items = await db.GroomerReserveItems.AsTracking().Where(x => x.GroomerReserveId == reserveId &&
                    ids.Contains(x.GroomerServicePackageId)).ToDictionaryAsync(x => x.GroomerServicePackageId);
                if (items.Count != quantities.Length)
                    return "پکیج انتخاب‌شده در ردیف‌های فعال این رزرو نیست.";
                foreach (var entry in quantities)
                {
                    var item = items[entry.PackageId];
                    item.PerformedQuantity = entry.Quantity;
                    extra += (entry.Quantity - 1) * item.PackagePrice;
                }
            }
        }

        var finalAmount = useInvoices ? (double)invoices.Sum(x => x.FinalAmount.Value)
            : quantities.Length > 0 ? bookedPrice + extra : input.FinalAmount ?? bookedPrice;
        if (input.FinalAmount.HasValue && (!double.IsFinite(input.FinalAmount.Value) || Math.Abs(input.FinalAmount.Value - finalAmount) > 0.01))
            return "مبلغ نهایی با جمع فاکتورها یا مبلغ خدمات انجام‌شده مطابقت ندارد.";
        var received = Math.Max(0, finalAmount - onlineAmount);
        if (input.NotReceived || (input.ReceivedAtVenue.HasValue &&
            (!double.IsFinite(input.ReceivedAtVenue.Value) || Math.Abs(input.ReceivedAtVenue.Value - received) > 0.01)))
            return "مبلغ پرداخت‌شده در محل باید برابر مبلغ نهایی منهای سهم آنلاین باشد.";

        input.FinalAmount = finalAmount;
        input.ReceivedAtVenue = received;
        if (quantities.Length > 0)
            await db.SaveChangesAsync();
        return null;
    }
}
