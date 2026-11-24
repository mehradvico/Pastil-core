using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ReserveCompleteSrv
{
    public static class ReserveFinalCommission
    {
        private sealed record Part(double Price, double Online, decimal Percent);

        public static async Task<(double Provider, double Site, decimal Percent)> CalculateAsync(
            IDataBaseContext context, string kind, long id, double final, double payment, double previousSite, decimal fallbackPercent)
        {
            List<Part> parts;
            if (kind == "clinic")
                parts = await context.ClinicReserveItems.AsNoTracking().Where(i => i.ClinicReserveId == id && i.Status != 3)
                    .Select(i => new Part(i.PackagePrice, i.OnlineAmount, i.CommissionPercent)).ToListAsync();
            else if (kind == "coach")
                parts = await context.CoachReserveItems.AsNoTracking().Where(i => i.CoachReserveId == id)
                    .Select(i => new Part(i.PackagePrice, i.OnlineAmount, i.CommissionPercent)).ToListAsync();
            else
            {
                parts = await context.GroomerReserveItems.AsNoTracking().Where(i => i.GroomerReserveId == id)
                    .Select(i => new Part(i.PackagePrice, i.OnlineAmount, i.CommissionPercent)).ToListAsync();
                var pickup = await context.GroomerReserves.AsNoTracking().Where(r => r.Id == id)
                    .Select(r => new { r.PickupFee, r.Groomer.CommissionPercent }).FirstAsync();
                if (pickup.PickupFee > 0) parts.Add(new Part(pickup.PickupFee, pickup.PickupFee, pickup.CommissionPercent));
            }
            var total = parts.Sum(p => p.Price);
            var percent = total > 0 ? parts.Sum(p => (decimal)p.Price * Math.Clamp(p.Percent, 0m, 100m)) / (decimal)total : fallbackPercent;
            // Preserve the discount funding that was actually applied to the online payment.
            var grossOnlineSite = parts.Sum(p => Math.Round((decimal)p.Online * Math.Clamp(p.Percent, 0m, 100m) / 100m,
                0, MidpointRounding.AwayFromZero));
            var siteDiscount = Math.Max(0m, grossOnlineSite - (decimal)previousSite);
            var site = (double)Math.Max(0m, Math.Round((decimal)final * Math.Clamp(percent, 0m, 100m) / 100m,
                0, MidpointRounding.AwayFromZero) - siteDiscount);
            return (payment - site, site, Math.Round(percent, 4));
        }
    }
}
