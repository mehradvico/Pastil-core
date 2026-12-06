using Application.Common.Enumerable;
using Application.Services.Order.PaymentSrv;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv
{
    // قواعد خالص یادآوری «پرداخت ناموفق» و «رزرو پرداخت‌نشده» (سند اتوماسیون پیام، سفر ۲؛ تأیید ۱۴۰۵/۰۸/۲۳).
    //   پرداخت ناموفق: پوش ۵ دقیقه بعد از شکست قطعی، یا بعد از پایان مهلت درگاه برای تلاش بی‌پاسخ.
    //   رزرو پرداخت‌نشده (همه‌ی انواع): پوش ۳۰ دقیقه بعد از شروع رزرو موقت.
    // هر پرداخت موفق کاربر بعد از آن تلاش، یادآوری را قطع می‌کند. ساعت سکوت در MarketingQuietHours است.
    public static class PaymentReminderRules
    {
        public static readonly TimeSpan FailedPushDelay = TimeSpan.FromMinutes(5);
        /// <summary>تلاشی که درگاه هنوز جوابش را نداده (IsSuccess = null) شاید کاربر هنوز در صفحه‌ی بانک باشد.</summary>
        public static readonly TimeSpan AbandonedPushDelay = PaymentAttemptRules.PendingAttemptLifetime;
        public static readonly TimeSpan FailedMaxAge = TimeSpan.FromHours(24);

        public static readonly TimeSpan UnpaidPushDelay = TimeSpan.FromMinutes(30);
        public static readonly TimeSpan UnpaidMaxAge = TimeSpan.FromHours(24);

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
            // Verification is still in progress. Defer an existing case so a later failure can resume it.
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

        // صفحه‌ی وب‌اپ برای پرداخت دوباره، بر اساس نوع پرداخت (Payment.CallBackTypeLabel)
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
