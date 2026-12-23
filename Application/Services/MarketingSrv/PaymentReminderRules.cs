using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Services.Order.PaymentSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv
{
    public static class PaymentReminderRules
    {
        public static readonly TimeSpan FailedPushDelay = TimeSpan.FromMinutes(5);
        /// <summary>تلاشی که درگاه هنوز جوابش را نداده (IsSuccess = null) شاید کاربر هنوز در صفحه‌ی بانک باشد.</summary>
        public static readonly TimeSpan AbandonedPushDelay = PaymentAttemptRules.PendingAttemptLifetime;
        public static readonly TimeSpan FailedMaxAge = TimeSpan.FromHours(24);

        public static readonly TimeSpan UnpaidPushDelay = TimeSpan.FromMinutes(30);
        public static readonly TimeSpan UnpaidMaxAge = TimeSpan.FromHours(24);

        internal static IQueryable<PushNotification> RecentUnpaidPushes(IDataBaseContext db, long userId, DateTime now)
        {
            var since = now - UnpaidMaxAge;
            return db.PushNotifications.AsNoTracking().Where(push => push.UserId == userId &&
                push.PushPattern.PushType.Label == nameof(PushTypeEnum.PushUnpaidReserve) &&
                (push.CreateDate > since || push.SentDate > since));
        }

        public static async Task<DateTime?> UnpaidReminderStartAsync(IDataBaseContext db, string kind,
            long reserveId, DateTime createdAt, CancellationToken ct)
        {
            var target = kind switch
            {
                "coach" => nameof(PaymentCallbackTypeEnum.CoachReserve),
                "clinic" => nameof(PaymentCallbackTypeEnum.ClinicReserve),
                "groomer" => nameof(PaymentCallbackTypeEnum.GroomerReserve),
                "pansion" => nameof(PaymentCallbackTypeEnum.PansionReserve),
                "school" => nameof(PaymentCallbackTypeEnum.SchoolReserve),
                "consultation" => nameof(PaymentCallbackTypeEnum.ConsultationPurchase),
                "trip" => nameof(PaymentCallbackTypeEnum.Trip),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            var reference = reserveId.ToString(CultureInfo.InvariantCulture);
            var attempts = await db.Payments.AsNoTracking()
                .Where(p => p.CallBackTypeLabel == target && p.CallBackId == reference)
                .GroupBy(p => p.CallBackId)
                .Select(g => new { Paid = g.Any(p => p.IsSuccess == true),
                    Verifying = g.Any(p => p.IsSuccess == null && p.GatewayStatus == PaymentAttemptRules.VerifyingGatewayStatus),
                    LatestOnline = g.Max(p => p.IsOnline ? (DateTime?)p.CreateDate : null) })
                .SingleOrDefaultAsync(ct);
            if (attempts?.Paid == true) return null;
            if (attempts?.Verifying == true) return DateTime.Now + PaymentAttemptRules.PendingAttemptLifetime;

            var earliest = createdAt + UnpaidPushDelay;
            var gatewayCloses = attempts?.LatestOnline + PaymentAttemptRules.PendingAttemptLifetime;
            return gatewayCloses > earliest ? gatewayCloses : earliest;
        }

        public static bool IsFailedPushDue(bool? isSuccess, DateTime attemptAt, DateTime now)
        {
            if (isSuccess == true)
                return false;
            var age = now - attemptAt;
            var delay = isSuccess == false ? FailedPushDelay : AbandonedPushDelay;
            return age >= delay && age <= FailedMaxAge;
        }

        public static bool IsUnpaidPushDue(DateTime createdAt, DateTime now)
        {
            var age = now - createdAt;
            return age >= UnpaidPushDelay && age <= UnpaidMaxAge;
        }

        public static string RetryPath(string callBackTypeLabel, string callBackId)
        {
            if (!Enum.TryParse<PaymentCallbackTypeEnum>(callBackTypeLabel, out var type))
                return "/";
            return type switch
            {
                PaymentCallbackTypeEnum.ProductOrder => "/orders",
                PaymentCallbackTypeEnum.Trip => string.IsNullOrWhiteSpace(callBackId) ? "/transportation" : "/trip/" + callBackId,
                PaymentCallbackTypeEnum.Wallet => "/wallet",
                PaymentCallbackTypeEnum.PastilAI => "/ai",
                PaymentCallbackTypeEnum.ConsultationPurchase => "/consultations",

                PaymentCallbackTypeEnum.PansionReserve or PaymentCallbackTypeEnum.SchoolReserve or
                PaymentCallbackTypeEnum.GroomerReserve or PaymentCallbackTypeEnum.ClinicReserve or
                PaymentCallbackTypeEnum.CoachReserve => "/reserve",
                _ => "/"
            };
        }
    }
}
