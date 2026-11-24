using Application.Common.Enumerable.Code;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv
{
    public partial class MessageAutomationService
    {
        private async Task CollectActivityAsync(DateTime now, CancellationToken ct)
        {
            var utc = DateTime.UtcNow;
            var from = utc.AddDays(-3);
            var events = await _context.UserActivityEvents.AsNoTracking().Where(e => e.CreateDate >= from &&
                (e.Type == "flow_step" || e.Type == "flow_done" || e.Type == "screen"))
                .Select(e => new { e.UserId, e.SessionId, e.Type, e.Screen, e.Target, e.CreateDate }).ToListAsync(ct);
            var flows = new[] { ("کلینیک: رزرو", "clinic"), ("مربی: رزرو", "coach"), ("آرایشگاه: رزرو", "groomer"), ("پانسیون: رزرو", "pansion"), ("مدرسه پت: رزرو", "school") };
            foreach (var (flow, kind) in flows)
            {
                foreach (var group in events.Where(e => e.Type == "flow_step" && e.Screen == flow).GroupBy(e => new { e.UserId, e.SessionId }))
                {
                    var first = group.Min(e => e.CreateDate);
                    var last = group.Max(e => e.CreateDate);
                    if (!MessageAutomationRules.InWindow(utc, last.AddHours(1), TimeSpan.FromDays(1))) continue;
                    if (events.Any(e => e.UserId == group.Key.UserId && e.SessionId == group.Key.SessionId && e.Type == "flow_done" && e.Screen == flow && e.CreateDate >= first)) continue;
                    // Reservation timestamps use server local time; activity timestamps are UTC.
                    var local = DateTime.SpecifyKind(first, DateTimeKind.Utc).ToLocalTime();
                    if (await HasReservationSinceAsync(group.Key.UserId, kind, local, ct)) continue;
                    Add("PushAutomationRES2", group.Key.UserId, $"abandoned-reserve:{kind}:{group.Key.SessionId}:{last.Ticks}", "/reserve", marketing: true, priority: 5,
                        valid: async () => !await HasReservationSinceAsync(group.Key.UserId, kind, local, ct) &&
                            !await _context.UserActivityEvents.AnyAsync(e => e.UserId == group.Key.UserId && e.SessionId == group.Key.SessionId && e.Screen == flow && e.Type == "flow_done" && e.CreateDate >= first, ct),
                        tokens: new[] { "مرکز انتخابی" });
                }
            }
            foreach (var group in events.Where(e => e.Type == "screen" && e.Screen != null && e.Screen.StartsWith("/store/products/")).GroupBy(e => new { e.UserId, e.Screen }))
            {
                var match = Regex.Match(group.Key.Screen, @"^/store/products/(\d+)/?$");
                if (!match.Success || group.Count() < 2 || utc < group.Max(e => e.CreateDate).AddDays(1) || !long.TryParse(match.Groups[1].Value, out var productId)) continue;
                var user = group.Key.UserId;
                if (await _context.CartItems.AnyAsync(i => i.CartStore.Cart.UserId == user && i.ProductItem.ProductId == productId, ct) ||
                    await _context.ProductOrderItems.AnyAsync(i => !i.Deleted && i.ProductItem.ProductId == productId && i.ProductOrderStore.ProductOrder.UserId == user && i.ProductOrderStore.ProductOrder.IsPaid, ct)) continue;
                var product = await _context.Products.AsNoTracking().Where(p => p.Id == productId && p.Active && !p.Deleted &&
                    _context.ProductItems.Any(i => i.ProductId == p.Id && i.Active && i.SystemActive && !i.Deleted && i.Quantity > 0))
                    .Select(p => p.Name).FirstOrDefaultAsync(ct);
                if (product == null) continue;
                Add("PushAutomationSTO2", user, "product-interest:" + productId + ":" + MessageAutomationRules.DateKey(utc.Date.AddDays(-(int)utc.DayOfWeek)), group.Key.Screen,
                    marketing: true, priority: 60, tokens: new[] { product });
            }
            foreach (var group in events.Where(e => e.Type == "screen" && e.Screen != null).GroupBy(e => new { e.UserId, e.Screen }))
            {
                var match = Regex.Match(group.Key.Screen, @"^/(clinic|coach|groomer|pansion|school)/(?:center|clinic|groomer|pansion|school)-(\d+)/?$");
                if (!match.Success || group.Count() < 2 || utc < group.Max(e => e.CreateDate).AddDays(1) || !long.TryParse(match.Groups[2].Value, out var venueId)) continue;
                var kind = match.Groups[1].Value;
                var flow = flows.Single(f => f.Item2 == kind).Item1;
                var user = group.Key.UserId;
                if (events.Any(e => e.UserId == user && e.Screen == flow && e.Type == "flow_step" && e.CreateDate >= group.Min(e => e.CreateDate))) continue;
                if (await HasReservationSinceAsync(user, kind, DateTime.MinValue, ct) || !await VenueVisibleAsync(kind, venueId, ct)) continue;
                Add("PushAutomationRES1", user, "venue-interest:" + kind + ":" + MessageAutomationRules.DateKey(utc.Date.AddDays(-(int)utc.DayOfWeek)), group.Key.Screen,
                    marketing: true, priority: 60, valid: async () => !await HasReservationSinceAsync(user, kind, DateTime.MinValue, ct) && await VenueVisibleAsync(kind, venueId, ct));
            }
        }

        private Task<bool> HasReservationSinceAsync(long user, string kind, DateTime from, CancellationToken ct) => kind switch
        {
            "clinic" => _context.ClinicReserves.AnyAsync(r => r.BookerId == user && r.CreateDate >= from && !r.IsCancel, ct),
            "coach" => _context.CoachReserves.AnyAsync(r => r.BookerId == user && r.CreateDate >= from && !r.IsCancel, ct),
            "groomer" => _context.GroomerReserves.AnyAsync(r => r.BookerId == user && r.CreateDate >= from && !r.IsCancel, ct),
            "pansion" => _context.PansionReserves.AnyAsync(r => r.BookerId == user && r.CreateDate >= from && !r.IsCancel, ct),
            _ => _context.SchoolReserves.AnyAsync(r => r.BookerId == user && r.CreateDate >= from && !r.IsCancel, ct)
        };

        private Task<bool> VenueVisibleAsync(string kind, long id, CancellationToken ct) => kind switch
        {
            "clinic" => _context.Clinics.AnyAsync(v => v.Id == id && v.Active && v.Approved && v.ShowToSite && !v.Deleted, ct),
            "coach" => _context.Coaches.AnyAsync(v => v.Id == id && v.Active && v.Approved && v.ShowToSite && !v.Deleted, ct),
            "groomer" => _context.Groomers.AnyAsync(v => v.Id == id && v.Active && v.Approved && v.ShowToSite && !v.Deleted, ct),
            "pansion" => _context.Pansions.AnyAsync(v => v.Id == id && v.Active && v.Approve && v.ShowToSite && !v.Deleted, ct),
            _ => _context.Schools.AnyAsync(v => v.Id == id && v.Active && v.Approve && v.ShowToSite && !v.Deleted, ct)
        };

        private async Task CollectRepeatPurchasesAsync(DateTime now, CancellationToken ct)
        {
            var from = now.AddDays(-50);
            var until = now.AddDays(-42);
            var groomers = await _context.GroomerReserves.AsNoTracking()
                .Where(r => r.Status == 2 && !r.IsCancel && r.DoneDate >= from && r.DoneDate <= until &&
                    !_context.GroomerReserves.Any(n => n.BookerId == r.BookerId && n.UserPetId == r.UserPetId && !n.IsCancel && n.CreateDate > r.DoneDate))
                .Select(r => new { r.Id, r.BookerId, r.UserPetId, Pet = r.UserPet.Name, Venue = r.Groomer.Name, r.GroomerId, r.DoneDate }).ToListAsync(ct);
            foreach (var r in groomers)
                Add("PushAutomationRES7", r.BookerId, "groomer-return:" + r.Id, "/groomer/groomer-" + r.GroomerId, marketing: true, priority: 40,
                    valid: async () => !await _context.GroomerReserves.AnyAsync(n => n.BookerId == r.BookerId && n.UserPetId == r.UserPetId && !n.IsCancel && n.CreateDate > r.DoneDate, ct), tokens: new[] { r.Pet, r.Venue });

            var checkupFrom = now.AddMonths(-12);
            var checkupUntil = now.AddMonths(-11);
            var clinics = await _context.ClinicReserves.AsNoTracking().Where(r => r.Status == 2 && !r.IsCancel && r.DoneDate >= checkupFrom && r.DoneDate <= checkupUntil &&
                !_context.ClinicReserves.Any(n => n.BookerId == r.BookerId && n.UserPetId == r.UserPetId && !n.IsCancel && n.CreateDate > r.DoneDate))
                .Select(r => new { r.Id, r.BookerId, Pet = r.UserPet.Name, Venue = r.Clinic.Name, r.ClinicId }).ToListAsync(ct);
            foreach (var r in clinics)
                Add("PushAutomationRES8", r.BookerId, "clinic-checkup:" + r.Id, "/clinic/center-" + r.ClinicId, marketing: true, priority: 40, tokens: new[] { r.Pet, r.Venue });

            var since = now.AddDays(-120);
            var orders = await _context.ProductOrders.AsNoTracking().Where(o => o.IsPaid && !o.Deleted && o.UserReceived == true && o.UserReceivedDate >= since)
                .Select(o => new { o.Id, o.UserId, At = o.UserReceivedDate.Value }).ToListAsync(ct);
            var orderIds = orders.Select(o => o.Id).ToList();
            foreach (var group in orders.GroupBy(o => o.UserId))
            {
                var last = group.MaxBy(o => o.At);
                if (MessageAutomationRules.InWindow(now, last.At.AddDays(60), TimeSpan.FromDays(7)) &&
                    !await HasPurchaseSinceAsync(last.UserId, last.At.AddTicks(1), ct))
                    Add("PushAutomationWIN3", last.UserId, "repurchase:" + last.Id, "/store", marketing: true, priority: 55,
                        valid: async () => !await HasPurchaseSinceAsync(last.UserId, last.At.AddTicks(1), ct));
                var first = group.MinBy(o => o.At);
                if (MessageAutomationRules.InWindow(now, first.At.AddDays(7), TimeSpan.FromDays(3)) &&
                    !await _context.ProductOrders.AnyAsync(o => o.UserId == first.UserId && o.IsPaid && !o.Deleted && o.UserReceived == true && o.UserReceivedDate < first.At, ct) &&
                    !await _context.ClinicReserves.AnyAsync(r => r.BookerId == first.UserId && !r.IsCancel, ct) &&
                    !await _context.CoachReserves.AnyAsync(r => r.BookerId == first.UserId && !r.IsCancel, ct) &&
                    !await _context.GroomerReserves.AnyAsync(r => r.BookerId == first.UserId && !r.IsCancel, ct) &&
                    !await _context.PansionReserves.AnyAsync(r => r.BookerId == first.UserId && !r.IsCancel, ct))
                    Add("PushAutomationCRS2", first.UserId, "first-order-services:" + first.Id, "/clinic", marketing: true, priority: 70);
            }
            // Only consumable categories with an observed personal buying interval; no invented pet ration.
            var items = await _context.ProductOrderItems.AsNoTracking().Where(i => !i.Deleted && !i.ProductOrderStore.Deleted && orderIds.Contains(i.ProductOrderStore.ProductOrderId) &&
                (i.ProductItem.Product.Category.Name.Contains("غذا") || i.ProductItem.Product.Category.Name.Contains("خاک") || i.ProductItem.Product.Category.Name.Contains("تشویقی")))
                .Select(i => new { OrderId = i.ProductOrderStore.ProductOrderId, i.ProductItem.ProductId, i.ProductItem.Product.Name, Category = i.ProductItem.Product.Category.Name }).ToListAsync(ct);
            var history = items.Join(orders, i => i.OrderId, o => o.Id, (i, o) => new { i.ProductId, i.Name, i.Category, o.UserId, o.At, o.Id });
            foreach (var group in history.GroupBy(x => new { x.UserId, x.ProductId }))
            {
                var purchases = group.DistinctBy(x => x.Id).OrderBy(x => x.At).ToList();
                var bucket = purchases[^1].Category.Contains("خاک") ? "خاک" : purchases[^1].Category.Contains("غذا") ? "غذا" : "تشویقی";
                var days = purchases.Count < 2 ? (bucket == "خاک" ? 21 : 30) : (purchases[^1].At - purchases[0].At).TotalDays / (purchases.Count - 1);
                if (days < 7 || days > 90) continue;
                var latest = purchases[^1];
                var due = latest.At.AddDays(days - 5);
                if (!MessageAutomationRules.InWindow(now, due, TimeSpan.FromDays(7))) continue;
                if (await _context.ProductOrderItems.AnyAsync(i => !i.Deleted && !i.ProductOrderStore.Deleted && i.ProductItem.Product.Category.Name.Contains(bucket) && i.ProductOrderStore.ProductOrder.UserId == group.Key.UserId &&
                    i.ProductOrderStore.ProductOrder.IsPaid && i.ProductOrderStore.ProductOrder.CreateDate > latest.At && !i.ProductOrderStore.ProductOrder.Deleted, ct)) continue;
                Add("PushAutomationSTO4", latest.UserId, $"replenish:{latest.Id}:{latest.ProductId}", "/store/products/" + latest.ProductId, marketing: true, priority: 40, tokens: new[] { latest.Name });
            }
        }
    }
}
