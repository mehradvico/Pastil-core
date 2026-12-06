using Application.Common.Enumerable.Code;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using Entities.Entities;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv
{
    public static class MarketingPushPolicy
    {
        public const int MaximumPerWeek = 3;
        public static bool WithinAllowance(DateTime[] contacts, DateTime now) =>
            !contacts.Any(at => at > now.AddHours(-24)) && contacts.Count(at => at > now.AddDays(-7)) < MaximumPerWeek;
        private static readonly long[] ExistingTypes = { 93, 178, 176, 177 };
        private static readonly string[] ExistingLabels = {
            nameof(PushTypeEnum.PushAbandonedCart), nameof(PushTypeEnum.PushAbandonedCartSecond),
            nameof(PushTypeEnum.PushPaymentFailed), nameof(PushTypeEnum.PushUnpaidReserve)
        };
        public static bool Applies(long type, string tag) => ExistingTypes.Contains(type) || (tag?.StartsWith("automation-marketing-", StringComparison.Ordinal) ?? false);

        public static async Task<bool> CanSendAsync(IDataBaseContext context, long userId)
        {
            var tehran = MarketingQuietHours.TehranNow();
            if (!MarketingQuietHours.IsPushAllowed(tehran)) return false;
            var now = DateTime.Now;
            var start = now.AddDays(-7);
            // Someone currently using the app does not need an interruption to return to it.
            var activeSince = DateTime.UtcNow.AddMinutes(-30);
            if (await context.UserActivityEvents.AsNoTracking().AnyAsync(e => e.UserId == userId && e.CreateDate >= activeSince)) return false;
            var contacts = await context.PushNotifications.AsNoTracking().Where(n => n.UserId == userId && n.CreateDate > start &&
                (ExistingLabels.Contains(n.PushPattern.PushType.Label) || n.PushPattern.Tag.StartsWith("automation-marketing-")))
                .Select(n => n.CreateDate).ToArrayAsync();
            return WithinAllowance(contacts, now);
        }

        public static async Task<PushPattern> GetScheduledBroadcastPatternAsync(IDataBaseContext context)
        {
            var pattern = await context.PushPatterns.AsNoTracking().Where(p => p.PushType.Label == "PushAutomationBroadcastContact" && p.IsActive).FirstOrDefaultAsync();
            if (pattern == null || await context.PushSettings.AnyAsync(s => s.PushPatternId == pattern.Id && !s.IsEnabled)) return null;
            return pattern;
        }

        public static async Task<PushNotification> ReserveScheduledBroadcastAsync(IDataBaseContext context, long userId, PushMessage message, PushPattern pattern, DateTime contactDate)
        {
            var transaction = context.CurrentTransaction == null ? await context.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted) : null;
            try
            {
                await context.AcquireTransactionLockAsync("marketing-push:" + userId);
                if (!await CanSendAsync(context, userId)) return null;
                var key = MessageAutomationRules.EventPath("/", "broadcast:" + message.Id + ":" + MessageAutomationRules.DateKey(contactDate));
                if (await context.PushNotifications.AnyAsync(n => n.UserId == userId && n.PushPatternId == pattern.Id && n.Token5 == key)) return null;
                var contact = new PushNotification { UserId = userId, PushPatternId = pattern.Id, CreateDate = DateTime.Now, IsSend = true,
                    Status = false, StatusText = "SCHEDULED_BROADCAST_RESERVED", Title = message.Title, Body = message.Body, Url = message.Url, Tag = pattern.Tag, Token5 = key };
                context.PushNotifications.Add(contact);
                await context.SaveChangesAsync();
                if (transaction != null) await transaction.CommitAsync();
                return contact;
            }
            finally { if (transaction != null) await transaction.DisposeAsync(); }
        }
    }
}
