using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Application.Common.Enumerable;
using Application.Services.CommonSrv.PushNotificationSrv;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Accounting.UserPetSrv;

public partial class UserPetService
{
    internal const string OwnerBirthdayLabel = "PushCustomerBirthday";

    public async Task SendOwnerBirthdayGreetingsAsync(CancellationToken cancellationToken = default)
    {
        var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TehranTimeZone);
        if (now.Hour < 9 || now.Hour >= 12) return;
        var oldest = await _context.Users.Where(u => u.BirthDate != null).MinAsync(u => u.BirthDate, cancellationToken);
        if (!oldest.HasValue) return;
        var calendar = new PersianCalendar();
        var year = calendar.GetYear(now.Date);
        var dates = AnniversaryDates(calendar, oldest.Value, now.Date);
        var eligible = _context.Users.Where(u => !u.Deleted && !u.Locked && u.BirthDate.HasValue &&
            dates.Contains(u.BirthDate.Value) && (!u.LastBirthdayGreetingYear.HasValue || u.LastBirthdayGreetingYear < year) &&
            _context.UserPets.Any(p => p.UserId == u.Id && !p.Deleted) &&
            _context.PushSubscriptions.Any(s => s.UserId == u.Id && s.IsActive && s.Platform != "panel" &&
                (s.Provider == (long)PushProviderEnum.WebPush || s.UserAgent == FcmSender.CustomerApp)));

        long after = 0;
        while (true)
        {
            var owners = await eligible.AsNoTracking().Where(u => u.Id > after)
                .OrderBy(u => u.Id).Select(u => u.Id).Take(100).ToListAsync(cancellationToken);
            if (owners.Count == 0) break;
            foreach (var id in owners)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await using var tx = await _context.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
                var account = eligible.Where(u => u.Id == id);
                // A competing worker waits for this write and then observes the committed year.
                if (await account.ExecuteUpdateAsync(s => s.SetProperty(u => u.LastBirthdayGreetingYear, (int?)year),
                    cancellationToken) == 0) continue;
                var recipient = await _context.UserPets.AsNoTracking()
                    .Where(p => p.UserId == id && !p.Deleted)
                    .OrderBy(p => p.Id).Select(p => new { p.Name, p.User.IsFemale }).FirstOrDefaultAsync(cancellationToken);
                if (recipient == null || string.IsNullOrWhiteSpace(recipient.Name)) continue;
                var yearKey = year.ToString(CultureInfo.InvariantCulture);
                // A due sendDate queues delivery through the usual FCM/Web Push dispatcher after commit.
                await _pushNotificationService.SendPushAsync(OwnerBirthdayLabel, id,
                    recipient.IsFemale ? "مامان" : "بابا", recipient.Name.Trim(),
                    id.ToString(CultureInfo.InvariantCulture), yearKey, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    sendDate: DateTime.Now);
                if (await _context.PushNotifications.AnyAsync(n => n.UserId == id && n.Token4 == yearKey &&
                    n.PushPattern.PushType.Label == OwnerBirthdayLabel, cancellationToken))
                    await tx.CommitAsync(cancellationToken);
            }
            after = owners[^1];
        }
    }

    private static List<DateTime> AnniversaryDates(PersianCalendar calendar, DateTime oldest, DateTime today)
    {
        var month = calendar.GetMonth(today);
        var day = calendar.GetDayOfMonth(today);
        var currentYear = calendar.GetYear(today);
        var lastDayOfShortEsfand = month == 12 && day == 29 && !calendar.IsLeapYear(currentYear);
        var dates = new List<DateTime>();
        for (var y = calendar.GetYear(oldest); y <= currentYear; y++)
        {
            if (day > calendar.GetDaysInMonth(y, month)) continue;
            dates.Add(calendar.ToDateTime(y, month, day, 0, 0, 0, 0));
            if (lastDayOfShortEsfand && calendar.IsLeapYear(y))
                dates.Add(calendar.ToDateTime(y, 12, 30, 0, 0, 0, 0));
        }
        return dates;
    }
}
