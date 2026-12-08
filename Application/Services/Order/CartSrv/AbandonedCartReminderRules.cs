using System;

namespace Application.Services.Order.CartSrv
{
    public static class AbandonedCartReminderRules
    {
        public const int MaxPushes = 2;

        public static readonly TimeSpan FirstPushIdle = TimeSpan.FromHours(1);
        public static readonly TimeSpan SecondPushIdle = TimeSpan.FromHours(3);
        public static readonly TimeSpan MinGapBetweenPushes = TimeSpan.FromHours(2);
        /// <summary>بعد از این مدت پوش دیگری نمی‌رود.</summary>
        public static readonly TimeSpan PushMaxAge = TimeSpan.FromHours(24);

        /// <summary>سبدی که کمتر از این مدت از آخرین کالایش گذشته اصلاً نامزد یادآوری نیست.</summary>
        public static TimeSpan MinIdle => FirstPushIdle;

        public const int ProductNameMaxLength = 30;

        public static int NextPush(DateTime lastActivity, DateTime now, int pushesSent, DateTime? lastPushAt)
        {
            var age = now - lastActivity;
            if (age > PushMaxAge || pushesSent >= MaxPushes)
                return 0;
            if (pushesSent == 0)
                return age >= FirstPushIdle ? 1 : 0;
            var gapOk = !lastPushAt.HasValue || now - lastPushAt.Value >= MinGapBetweenPushes;
            return age >= SecondPushIdle && gapOk ? 2 : 0;
        }

        public static string ShortProductName(string name)
        {
            var clean = string.Join(' ', (name ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            if (clean.Length <= ProductNameMaxLength)
                return clean;
            var cut = clean.Substring(0, ProductNameMaxLength);
            var lastSpace = cut.LastIndexOf(' ');
            return (lastSpace > 10 ? cut.Substring(0, lastSpace) : cut).TrimEnd() + "…";
        }

        public static string FirstNameOnly(string firstName)
        {
            var parts = (firstName ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length > 0 ? parts[0] : null;
        }
    }
}
