using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ReserveDebtSrv
{
    public static class ReserveDebtRules
    {
        public const int LockAfterDays = 7;

        public static DateTime DueDate(DateTime unpaidDate) => unpaidDate.AddDays(LockAfterDays);

        public static bool IsLocked(IEnumerable<DateTime?> openDebtDates, DateTime now)
            => (openDebtDates ?? Enumerable.Empty<DateTime?>()).Any(d => d.HasValue && now >= DueDate(d.Value));

        public static int DaysLeft(DateTime unpaidDate, DateTime now)
            => Math.Max(0, (int)Math.Ceiling((DueDate(unpaidDate) - now).TotalDays));

        public static async Task<bool> IsLockedAsync(IDataBaseContext context, long userId, DateTime now)
        {
            if (userId <= 0)
                return false;

            return await VenueReserveDebtQueries.Overdue(context.CoachReserves.AsNoTracking(), userId, now).AnyAsync()
                   || await VenueReserveDebtQueries.Overdue(context.ClinicReserves.AsNoTracking(), userId, now).AnyAsync()
                   || await VenueReserveDebtQueries.Overdue(context.GroomerReserves.AsNoTracking(), userId, now).AnyAsync()
                || await VenueReserveDebtQueries.Overdue(context.PansionReserves, userId, now).AnyAsync()
                || await VenueReserveDebtQueries.Overdue(context.SchoolReserves, userId, now).AnyAsync();
        }

        /// <summary>
        /// مانده‌ی حضوری که با «دریافت نشد» بدهی کاربر می‌شود: مبلغ نهایی منهای آنچه کاربر آنلاین پرداخته
        /// (پیش‌پرداخت + تخفیف کد که سهم سایت است). قبلاً کل مبلغ نهایی بدهی می‌شد و پیش‌پرداخت دوبار گرفته می‌شد.
        /// </summary>
        public static double UnpaidRemainder(double finalPrice, double prePaymentPrice, double rebatePrice) =>
            Math.Max(0, Math.Round(finalPrice - (prePaymentPrice + rebatePrice), 2));

        public static double SiteShareOf(double amount, decimal commissionPercent)
            => (double)((decimal)amount * commissionPercent / 100m);

        public static readonly int[] ReminderSlotHours = { 10, 15, 20 };
        public const int ReminderQuietFromHour = 22;

        public static int? CurrentReminderSlot(DateTime now)
        {
            if (now.Hour >= ReminderQuietFromHour || now.Hour < ReminderSlotHours[0])
                return null;
            var slot = 0;
            for (var i = 0; i < ReminderSlotHours.Length; i++)
                if (now.Hour >= ReminderSlotHours[i])
                    slot = i + 1;
            return slot;
        }

        public static string ReminderKey(DateTime now, int slot) =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"debt:{now:yyyyMMdd}-{slot}");

        public static string CollectedKey(long reserveId) =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"debtpaid:{reserveId}");

        public static string CollectedKey(long reserveId, ReserveDebtKindEnum kind) =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"debtpaid:{(int)kind}-{reserveId}");

        public static bool WalletCovers(double balance, double amount) => balance + 0.01 >= amount;
    }
}
