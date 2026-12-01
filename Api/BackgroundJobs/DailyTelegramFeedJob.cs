using Application.Common.Helpers;
using Application.Services.FinanceSrvs.FinanceReportSrv;
using Application.Services.Setting.NoticeSrv.Iface;
using Hangfire;
using Hangfire.Server;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System.Globalization;
using System.Text;

namespace Api.BackgroundJobs;

public sealed class DailyTelegramFeedJob(IDataBaseContext db, ITelegramNoticeService telegram)
{
    private static readonly CultureInfo Persian = CultureInfo.GetCultureInfo("fa-IR");
    private sealed record Counts(long Total, long New, long Previous);

    [DisableConcurrentExecution(120)]
    [AutomaticRetry(Attempts = 3)]
    public async Task RunAsync(string timeZoneId, PerformContext context, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        // Use the scheduled occurrence even if Hangfire processes or retries the job on another day.
        var occurrence = context.GetJobParameter<long?>("Time");
        var scheduledUtc = occurrence.HasValue
            ? DateTimeOffset.FromUnixTimeSeconds(occurrence.Value).UtcDateTime
            : context.BackgroundJob.CreatedAt;
        // The API and payment service persist CreateDate as Tehran wall-clock time (see docker-compose.yml).
        var end = TimeZoneInfo.ConvertTimeFromUtc(scheduledUtc, zone).Date;
        var day = end.AddDays(-1);
        var previousDay = day.AddDays(-1);
        var dayKey = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var sentKey = "pastil-telegram-feed:sent:" + day.ToString("yyyy", CultureInfo.InvariantCulture);
        if (context.Connection.GetAllEntriesFromHash(sentKey)?.ContainsKey(dayKey) == true)
            return;

        var users = await CountAsync(db.Users.Where(u => !u.Deleted).Select(u => u.CreateDate));
        var completedTotal = await BookingCompletionDates(requireRecordedDate: false).LongCountAsync(d => d < end, ct);
        // A legacy completion with an unknown delivery/service date belongs only in the cumulative total.
        var recentCompletions = await CountAsync(BookingCompletionDates(requireRecordedDate: true).Where(d => d >= previousDay));
        var orders = recentCompletions with { Total = completedTotal };
        var providers = await CountAsync(db.Providers.Where(p => !p.Deleted && !p.User.Deleted).Select(p => p.CreateDate));

        var today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone).Date;
        var message = FormatMessage(today, day, users, orders, providers);
        await telegram.SendFeedReportAsync(message.Text, message.Entities, ct);
        context.Connection.SetRangeInHash(sentKey, new Dictionary<string, string> { [dayKey] = context.BackgroundJob.Id });

        async Task<Counts> CountAsync(IQueryable<DateTime> dates) =>
            await dates.Where(d => d < end).GroupBy(d => 1)
                .Select(g => new Counts(g.LongCount(), g.LongCount(d => d >= day),
                    g.LongCount(d => d >= previousDay && d < day)))
                .SingleOrDefaultAsync(ct) ?? new Counts(0, 0, 0);
    }

    private IQueryable<DateTime> BookingCompletionDates(bool requireRecordedDate)
    {
        var orders = db.ProductOrders.Where(o => o.CancelledDate == null && (!requireRecordedDate || o.UserReceivedDate.HasValue));
        var clinics = db.ClinicReserves.Where(r => !requireRecordedDate || r.DoneDate.HasValue);
        var groomers = db.GroomerReserves.Where(r => !requireRecordedDate || r.DoneDate.HasValue);
        var coaches = db.CoachReserves.Where(r => !requireRecordedDate || r.DoneDate.HasValue);
        var pansions = db.PansionReserves.Where(r => !requireRecordedDate || r.DoneDate.HasValue);
        var schools = db.SchoolReserves.Where(r => !requireRecordedDate || r.DoneDate.HasValue);

        return CompletedRevenueQueries.Orders(orders).Select(f => f.CompletedAt)
            .Concat(CompletedRevenueQueries.Clinics(clinics).Select(f => f.CompletedAt))
            .Concat(CompletedRevenueQueries.Groomers(groomers).Select(f => f.CompletedAt))
            .Concat(CompletedRevenueQueries.Coaches(coaches).Select(f => f.CompletedAt))
            .Concat(CompletedRevenueQueries.Pansions(pansions).Select(f => f.CompletedAt))
            .Concat(CompletedRevenueQueries.Schools(schools).Select(f => f.CompletedAt));
    }

    private static (string Text, List<TelegramTextEntity> Entities) FormatMessage(
        DateTime today, DateTime day, Counts users, Counts orders, Counts providers)
    {
        var text = new StringBuilder();
        var entities = new List<TelegramTextEntity>();
        AppendStyled("🌙 پاستیل فید | گزارش شبانه", "bold");
        text.Append("\n📅 امروز، ").Append(PersianDate(today)).Append('\n');
        AppendStyled("آمار " + PersianDate(day), "italic");

        AppendSection("🐾 کاربران", "کل کاربران", "کاربران جدید", users);
        AppendSection("🛍️ سفارش‌های تحویل‌شده و رزروهای تکمیل‌شده", "مجموع تا پایان این روز", "تحویل یا تکمیل در این روز", orders);
        AppendSection("🤝 ارائه‌دهندگان", "کل ارائه‌دهندگان", "ارائه‌دهندگان جدید", providers);

        return (text.ToString(), entities);

        void AppendStyled(string value, string type)
        {
            entities.Add(new TelegramTextEntity(type, text.Length, value.Length));
            text.Append(value);
        }

        void AppendSection(string heading, string totalLabel, string newLabel, Counts counts)
        {
            text.Append("\n\n");
            AppendStyled(heading, "bold");
            text.Append('\n').Append(totalLabel).Append(": ");
            AppendStyled(PersianNumber(counts.Total, "N0"), "code");
            text.Append('\n').Append(newLabel).Append(": ");
            AppendStyled(PersianNumber(counts.New, "N0"), "code");
            text.Append("\nرشد نسبت به روز قبل: ");
            AppendStyled(GrowthText(counts.New, counts.Previous), "bold");
        }
    }

    private static string GrowthText(long current, long previous)
    {
        if (current == previous) return "۰٪";
        if (previous == 0) return "بدون مبنای مقایسه";
        var change = (current - previous) * 100m / previous;
        return (change > 0 ? "📈 " : "📉 −") + PersianNumber(Math.Abs(change), "0.##") + "٪";
    }

    private static string PersianNumber(decimal number, string format) =>
        SearchNormalizeHelper.ToPersianDigits(number.ToString(format, Persian));

    private static string PersianDate(DateTime date) =>
        SearchNormalizeHelper.ToPersianDigits(date.ToString("dddd d MMMM yyyy", Persian));
}
