using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Common.Analytics;

public static class PaymentAttributionCapture
{
    public static async Task<PaymentLinkAttribution> CreateAsync(IDataBaseContext db, Payment payment, string header)
    {
        if (string.IsNullOrEmpty(header) || header.Length > 650 || payment.UserId <= 0) return null;
        var owner = payment.UserId;
        string kind; long vendor;
        if (payment.CallBackTypeLabel == "ProductOrder")
        {
            kind = "store";
            var orderId = payment.ProductOrderId ?? payment.CallBackId;
            var stores = await db.ProductOrderStores.AsNoTracking()
                .Where(row => row.ProductOrderId == orderId && !row.Deleted && row.ProductOrder.UserId == owner)
                .Select(row => row.StoreId).Distinct().Take(2).ToListAsync();
            // A payment covering multiple vendors cannot be fully credited to one of them.
            if (stores.Count != 1) return null;
            vendor = stores[0];
        }
        else
        {
            if (!long.TryParse(payment.CallBackId, out var id) || id <= 0) return null;
            (kind, vendor) = payment.CallBackTypeLabel switch
            {
                "ClinicReserve" => ("clinic", await db.ClinicReserves.Where(r => r.Id == id && r.BookerId == owner).Select(r => r.ClinicId).FirstOrDefaultAsync()),
                "GroomerReserve" => ("groomer", await db.GroomerReserves.Where(r => r.Id == id && r.BookerId == owner).Select(r => r.GroomerId).FirstOrDefaultAsync()),
                "CoachReserve" => ("coach", await db.CoachReserves.Where(r => r.Id == id && r.BookerId == owner).Select(r => r.CoachId).FirstOrDefaultAsync()),
                "SchoolReserve" => ("school", await db.SchoolReserves.Where(r => r.Id == id && r.BookerId == owner).Select(r => r.SchoolCourse.SchoolId).FirstOrDefaultAsync()),
                "PansionReserve" => ("pansion", await db.PansionReserves.Where(r => r.Id == id && r.BookerId == owner).Select(r => r.PansionId).FirstOrDefaultAsync()),
                _ => ("", 0L),
            };
        }
        var source = AttributionRules.Select(header, kind, vendor);
        return source is null ? null : new PaymentLinkAttribution { Payment = payment,
            VendorKind = source.Kind, VendorId = source.VendorId, LinkId = source.LinkId, CapturedAtUtc = DateTime.UtcNow };
    }
}
