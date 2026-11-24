using Entities.Entities.CommonField;
using System;
using System.Linq;

namespace Application.Services.ReserveDebtSrv
{
    public enum ReserveDebtKindEnum
    {
        Coach = 1,
        Clinic = 2,
        Groomer = 3,
        Pansion = 4,
        School = 5,
    }

    /// <summary>
    /// بدهی رزروهای مربی/کلینیک/آرایشگاه (IVenueCompletableReserve) با همان قاعده‌ی بدهی همراه: مهلت ۷ روز از DoneDate،
    /// کسر خودکار از کیف پول، یادآوری و قفل رزرو جدید. کوئری‌ها عمومی‌اند تا تست ترجمه‌ی SQL داشته باشند.
    /// </summary>
    public static class VenueReserveDebtQueries
    {
        public static IQueryable<T> Open<T>(IQueryable<T> source) where T : class, IVenueCompletableReserve =>
            source.Where(r => r.NotReceived && r.DebtAmount > 0 && r.DebtPaidDate == null && !r.IsCancel && r.DoneDate != null);

        // مهلت تمام‌شده: DoneDate <= now − ۷ روز
        public static IQueryable<T> Overdue<T>(IQueryable<T> source, long userId, DateTime now) where T : class, IVenueCompletableReserve
        {
            var threshold = now.AddDays(-ReserveDebtRules.LockAfterDays);
            return Open(source).Where(r => r.BookerId == userId && r.DoneDate <= threshold);
        }
    }
}
