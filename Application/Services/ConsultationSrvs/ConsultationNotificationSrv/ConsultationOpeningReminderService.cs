using Application.Common.Helpers;
using Application.Common.Interface;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.ConsultationSrvs.ConsultationBookingSrv;
using Microsoft.EntityFrameworkCore;
using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ConsultationSrvs.ConsultationNotificationSrv;

public sealed class ConsultationOpeningReminderService(IDataBaseContext context, IPushNotificationService push)
{
    private const string PushLabel = "PushConsultationOpeningReminder";
    private const int OpeningGraceMinutes = 5;

    public async Task QueueDueAsync(CancellationToken cancellationToken)
    {
        var now = VenueBookingDates.TehranNow();
        var weekDayId = ConsultationBookingRules.WeekDayId(now);
        var minuteOfDay = (int)now.TimeOfDay.TotalMinutes;
        var dayKey = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

        var clinicWindows = context.ClinicTimes.AsNoTracking()
            .Where(time => time.WeekDayId == weekDayId && time.Active && !time.Deleted
                && time.Clinic.Active && time.Clinic.Approved && !time.Clinic.Deleted
                && !time.Clinic.Owner.Deleted && !time.Clinic.Owner.Locked)
            .Select(time => new { VenueType = "clinic", VenueId = time.ClinicId, time.Clinic.OwnerId, time.StartTime, time.EndTime });
        var coachWindows = context.CoachTimes.AsNoTracking()
            .Where(time => time.WeekDayId == weekDayId && time.Active && !time.Deleted
                && time.Coach.Active && time.Coach.Approved && !time.Coach.Deleted
                && !time.Coach.Owner.Deleted && !time.Coach.Owner.Locked)
            .Select(time => new { VenueType = "coach", VenueId = time.CoachId, time.Coach.OwnerId, time.StartTime, time.EndTime });

        var windows = await clinicWindows.Concat(coachWindows).ToListAsync(cancellationToken);
        var due = windows
            .Select(window => new
            {
                window.VenueType,
                window.VenueId,
                window.OwnerId,
                Start = ConsultationBookingRules.ParseTime(window.StartTime),
                End = ConsultationBookingRules.ParseTime(window.EndTime)
            })
            .Where(window => window.Start.HasValue && window.End.HasValue && window.Start.Value < window.End.Value)
            .GroupBy(window => (window.VenueType, window.VenueId))
            .Select(group => group.OrderBy(window => window.Start.Value).First())
            .Where(opening => minuteOfDay >= opening.Start.Value && minuteOfDay < opening.End.Value
                && minuteOfDay < opening.Start.Value + OpeningGraceMinutes)
            .Select(opening => new
            {
                opening.OwnerId,
                Key = string.Create(CultureInfo.InvariantCulture, $"{opening.VenueType}:{opening.VenueId}:{dayKey}")
            })
            .ToList();
        if (due.Count == 0) return;

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await context.AcquireTransactionLockAsync($"consultation-opening-reminder:{dayKey}", cancellationToken: cancellationToken);
        var dueKeys = due.Select(reminder => reminder.Key).ToArray();
        var existingKeys = await context.PushNotifications.AsNoTracking()
            .Where(notification => notification.PushPattern.PushType.Label == PushLabel && dueKeys.Contains(notification.Token1))
            .Select(notification => notification.Token1)
            .ToListAsync(cancellationToken);
        var queued = existingKeys.ToHashSet(StringComparer.Ordinal);
        var sendDate = DateTime.Now;

        foreach (var reminder in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!queued.Contains(reminder.Key))
                await push.SendPushAsync(PushLabel, reminder.OwnerId, token1: reminder.Key, sendDate: sendDate);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
