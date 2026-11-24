using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Entities.Entities.ShippingField;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv
{
    public partial class MessageAutomationService
    {
        private async Task CollectOrdersAsync(DateTime now, CancellationToken ct)
        {
            var from = now.AddDays(-8);
            var utcFrom = DateTime.UtcNow.AddDays(-8);
            var cancelled = (long)ProductOrderStateEnum.ProductOrderState_Canceled;
            var orders = await _context.ProductOrders.AsNoTracking()
                .Where(o => o.IsPaid && !o.Deleted && o.ProductOrderStateId != cancelled &&
                    (o.CreateDate >= from || o.SentDate >= from || o.UserReceivedDate >= from || o.PostShippedNotifiedAtUtc >= utcFrom))
                .Select(o => new { o.Id, o.OrderCode, o.UserId, o.ProductOrderStatusId, o.SentDate, o.CreateDate,
                    o.UserReceived, o.UserReceivedDate, o.TrackingCode, o.PostShippedNotifiedAtUtc }).ToListAsync(ct);
            foreach (var order in orders)
            {
                var target = "/reserve/order-" + Uri.EscapeDataString(order.Id);
                var key = "order:" + order.Id;
                if (order.ProductOrderStatusId == (long)ProductOrderStatusEnum.ProductOrderStatus_Send && order.SentDate.HasValue)
                {
                    var nonMiare = await _context.ProductOrderStores.AsNoTracking().AnyAsync(s => s.ProductOrderId == order.Id && !s.Deleted && s.ShippingProvider != ShippingProviderEnum.Miare, ct);
                    if (nonMiare && !string.IsNullOrWhiteSpace(order.TrackingCode) && (order.SentDate >= now.AddDays(-1) || order.PostShippedNotifiedAtUtc >= DateTime.UtcNow.AddDays(-1)))
                        Add("PushAutomationAFT5", order.UserId, key + ":post-shipped", target,
                            tokens: new[] { order.OrderCode, order.TrackingCode });
                    var receiptDue = string.IsNullOrWhiteSpace(order.TrackingCode) ? order.SentDate.Value.Date.AddDays(1) : order.SentDate.Value.AddDays(3);
                    if (nonMiare && order.UserReceived == null && MessageAutomationRules.InWindow(now, receiptDue, TimeSpan.FromDays(3)))
                        Add("PushAutomationOrderReceiptQuestion", order.UserId, key + ":ask-receipt", target,
                            valid: () => _context.ProductOrders.AnyAsync(o => o.Id == order.Id && !o.Deleted && o.UserReceived == null && o.ProductOrderStateId != cancelled && o.ProductOrderStatusId == (long)ProductOrderStatusEnum.ProductOrderStatus_Send, ct),
                            tokens: new[] { order.OrderCode });
                }
                if (order.UserReceived == false && order.UserReceivedDate >= now.AddDays(-1) &&
                    !await _context.OrderDeliveryResolutions.AnyAsync(r => r.ProductOrderId == order.Id && r.ReportedAt == order.UserReceivedDate, ct))
                    Add("PushAutomationAFT7", order.UserId, key + ":not-received:" + order.UserReceivedDate.Value.Ticks, target, tokens: new[] { order.OrderCode });

                if (order.UserReceived == true && order.UserReceivedDate.HasValue &&
                    MessageAutomationRules.InWindow(now, order.UserReceivedDate.Value.AddDays(2), TimeSpan.FromDays(3)))
                {
                    var product = await _context.ProductOrderItems.AsNoTracking().Where(i => !i.Deleted && !i.ProductOrderStore.Deleted &&
                        i.ProductOrderStore.ProductOrderId == order.Id && !_context.ProductComments.Any(c => c.ProductId == i.ProductItem.ProductId && c.UserId == order.UserId))
                        .OrderBy(i => i.Id).Select(i => new { i.ProductItem.Product.Name, i.ProductItem.ProductId }).FirstOrDefaultAsync(ct);
                    if (product != null) Add("PushAutomationSTO5", order.UserId, key + ":review", "/store/products/" + product.ProductId, marketing: true, tokens: new[] { product.Name });
                }
                if (order.ProductOrderStatusId != (long)ProductOrderStatusEnum.ProductOrderStatus_Insert || now < order.CreateDate.AddHours(2)) continue;
                var stores = await _context.ProductOrderStores.AsNoTracking().Where(s => s.ProductOrderId == order.Id && !s.Deleted && s.ShippingProvider != ShippingProviderEnum.Miare)
                    .Select(s => new { s.StoreId, Users = s.Store.Users.Select(u => u.Id).ToList() }).ToListAsync(ct);
                foreach (var store in stores)
                    foreach (var userId in store.Users.Distinct())
                        Add("PushAutomationPRV2", userId, key + ":prepare:" + store.StoreId, "/sellerProfile", priority: 2,
                            valid: () => _context.ProductOrders.AnyAsync(o => o.Id == order.Id && !o.Deleted && o.IsPaid && o.ProductOrderStatusId == (long)ProductOrderStatusEnum.ProductOrderStatus_Insert && o.ProductOrderStateId != cancelled, ct),
                            tokens: new[] { order.OrderCode, Math.Floor((now - order.CreateDate).TotalHours).ToString() });
                if (stores.Count > 0 && now >= order.CreateDate.AddHours(48))
                    Add("PushAutomationPRV2Variant2", order.UserId, key + ":late", target, tokens: new[] { order.OrderCode });
                if (stores.Count > 0 && now >= order.CreateDate.AddHours(24))
                    await EscalateAsync(key + ":prepare-admin", "سفارش فروشگاه", order.OrderCode, "پس از ۲۴ ساعت هنوز آماده نشده است", ct);
            }

            var trips = await _context.Trips.AsNoTracking().Where(t => t.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted && t.UserRate == 0 &&
                t.ProgressUpdateDate >= now.AddDays(-2) && t.ProgressUpdateDate <= now.AddMinutes(-30))
                .Select(t => new { t.Id, t.UserId, Pet = t.UserPet.Name, Driver = t.Driver.Owner.FirstName }).ToListAsync(ct);
            foreach (var trip in trips)
                Add("PushAutomationAFT12", trip.UserId, "trip-review:" + trip.Id, "/reserve", marketing: true,
                    valid: () => _context.Trips.AnyAsync(t => t.Id == trip.Id && t.UserRate == 0 && t.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted, ct), tokens: new[] { trip.Pet ?? "پتت", trip.Driver });

            var consultations = await _context.ConsultationPurchases.AsNoTracking()
                .Where(p => p.Status == (int)ConsultationPurchaseStatusEnum.Completed && p.ReviewedAt == null &&
                    p.OnlineSession.EndDate >= now.AddDays(-2) && p.OnlineSession.EndDate <= now.AddHours(-1))
                .Select(p => new { p.Id, p.UserId, p.AgentUser.FirstName }).ToListAsync(ct);
            foreach (var p in consultations)
                Add("PushAutomationAFT11", p.UserId, "consultation-review:" + p.Id, "/consultations", marketing: true,
                    valid: () => _context.ConsultationPurchases.AnyAsync(x => x.Id == p.Id && x.Status == (int)ConsultationPurchaseStatusEnum.Completed && x.ReviewedAt == null, ct),
                    tokens: new[] { "پتت", p.FirstName ?? "مشاور" });
        }
    }
}
