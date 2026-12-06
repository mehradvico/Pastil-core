using Application.Common.Enumerable.Code;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.MarketingSrv;
using Application.Services.Order.CartSrv.Iface;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.CartSrv
{
    public class AbandonedCartReminderService : IAbandonedCartReminderService
    {
        private const int QueryChunkSize = 500;

        private readonly IDataBaseContext _context;
        private readonly IPushNotificationService _pushService;
        private readonly ILogger<AbandonedCartReminderService> _logger;

        public AbandonedCartReminderService(
            IDataBaseContext context,
            IPushNotificationService pushService,
            ILogger<AbandonedCartReminderService> logger)
        {
            _context = context;
            _pushService = pushService;
            _logger = logger;
        }

        private sealed class Candidate
        {
            public long UserId { get; init; }
            public DateTime LastActivity { get; init; }
            public string ProductName { get; init; }
        }

        // کاربران لاگین‌کرده‌ای که الان واقعاً کالایی (موجود و فعال) در سبدشان دارند. سبد خالی‌شده (کاربر حذف کرده یا سفارش داده)
        // هیچ ردیف CartItem ندارد، پس خودبه‌خود کنار می‌رود؛ این چک در لحظه‌ی ارسال از روی داده‌ی زنده انجام می‌شود.
        private async Task<List<Candidate>> LoadCandidatesAsync(DateTime now, CancellationToken cancellationToken)
        {
            var from = now - AbandonedCartReminderRules.PushMaxAge;
            var rows = await _context.CartItems.AsNoTracking()
                .Where(item => item.Count > 0
                               && item.CreateDate >= from
                               && item.CartStore.Cart.UserId != null
                               && item.ProductItem.Active && item.ProductItem.SystemActive && !item.ProductItem.Deleted
                               && item.ProductItem.Quantity > 0
                               && item.ProductItem.Product.Active && !item.ProductItem.Product.Deleted)
                .Select(item => new
                {
                    UserId = item.CartStore.Cart.UserId.Value,
                    item.CreateDate,
                    item.ProductItem.Product.Name
                })
                .ToListAsync(cancellationToken);

            return rows
                .GroupBy(row => row.UserId)
                .Select(group =>
                {
                    var latest = group.OrderByDescending(row => row.CreateDate).First();
                    return new Candidate { UserId = group.Key, LastActivity = latest.CreateDate, ProductName = latest.Name };
                })
                .Where(candidate => now - candidate.LastActivity >= AbandonedCartReminderRules.MinIdle)
                .ToList();
        }

        public async Task<int> SendPushRemindersAsync(CancellationToken cancellationToken = default)
        {
            if (!MarketingQuietHours.IsPushAllowed(MarketingQuietHours.TehranNow()))
                return 0;
            var now = DateTime.Now;
            var candidates = await LoadCandidatesAsync(now, cancellationToken);
            if (candidates.Count == 0)
                return 0;

            var firstTypeId = (long)PushTypeEnum.PushAbandonedCart;
            var secondTypeId = (long)PushTypeEnum.PushAbandonedCartSecond;
            var minActivity = candidates.Min(c => c.LastActivity);
            var sent = new List<(long UserId, DateTime CreateDate)>();
            foreach (var chunk in candidates.Select(c => c.UserId).Chunk(QueryChunkSize))
            {
                var ids = chunk.ToList();
                var rows = await _context.PushNotifications.AsNoTracking()
                    .Where(n => ids.Contains(n.UserId) && (n.PushPattern.PushTypeId == firstTypeId || n.PushPattern.PushTypeId == secondTypeId) && n.CreateDate >= minActivity)
                    .Select(n => new { n.UserId, n.CreateDate })
                    .ToListAsync(cancellationToken);
                sent.AddRange(rows.Select(r => (r.UserId, r.CreateDate)));
            }

            var count = 0;
            foreach (var candidate in candidates)
            {
                var mine = sent.Where(s => s.UserId == candidate.UserId && s.CreateDate >= candidate.LastActivity).ToList();
                var step = AbandonedCartReminderRules.NextPush(candidate.LastActivity, now, mine.Count,
                    mine.Count == 0 ? null : mine.Max(s => s.CreateDate));
                if (step == 0)
                    continue;
                try
                {
                    var name = AbandonedCartReminderRules.ShortProductName(candidate.ProductName);
                    if (string.IsNullOrWhiteSpace(name))
                        name = Resource.Notification.AbandonedCartDefaultProductName;
                    await _pushService.SendPushAsync(step == 1 ? PushTypeEnum.PushAbandonedCart : PushTypeEnum.PushAbandonedCartSecond,
                        candidate.UserId, token1: name);
                    count++;
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "Abandoned cart push failed for user {UserId}.", candidate.UserId);
                }
            }
            return count;
        }

        // Previously enqueued Hangfire invocations can still resolve this method during rollout.
        public Task<int> SendSmsRemindersAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
    }
}
