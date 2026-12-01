using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Common.Enumerable.Message;
using Application.Services.CommonSrv.PushNotificationSrv;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.ReserveRescheduleSrv;
using Application.Services.Setting.MessageSenderSrv.Iface;
using Application.Services.Setting.NoticeSrv;
using Application.Services.Setting.NoticeSrv.Iface;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ClinicSrvs
{
    /// <summary>
    /// همه‌ی پوش و پیامک‌های کلینیک یک‌جا. هیچ متدی خطا پرت نمی‌کند (شکست اعلان نباید رزرو/پرداخت را برگرداند).
    /// پیامک بدون ردیف SmsSetting بی‌صدا ارسال نمی‌شود؛ ساخت قالب‌ها: scripts/SeedClinicSms.sql
    /// </summary>
    public interface IClinicNotifier
    {
        Task ClinicDecidedAsync(long clinicId, bool approved, string reason);
        Task ReservePaidAsync(long reserveId);
        Task ReserveApprovedAsync(long reserveId);
        Task ReserveRejectedAsync(long reserveId, string reason);
        Task ReserveExpiredAsync(long reserveId);
        Task ReserveCancelledByBookerAsync(long reserveId);
        Task ReserveCancelledByAdminAsync(long reserveId, string reason);
        Task ReserveRescheduledAsync(long reserveId, bool byOwner, DateTime oldDoDate);
        Task TripRescheduledForDriverAsync(long reserveId, long tripId);
        Task StaffInvitedAsync(long clinicId, long userId);
        /// <summary>به پرسنلی که مالک رزرو را به او سپرد (همان قالب «رزرو به شما اختصاص داده شد»، مسیر /operator). Token1 = نام خدمت، Token2 = نام مشتری.</summary>
        Task ReserveAssignedAsync(long reserveId);
    }

    public class ClinicNotifier : IClinicNotifier
    {
        private readonly IDataBaseContext _context;
        private readonly IPushNotificationService _push;
        private readonly IMessageSenderService _sms;
        private readonly ILogger<ClinicNotifier> _logger;
        private readonly INoticeEventService _notices;

        public ClinicNotifier(IDataBaseContext context, IPushNotificationService push, IMessageSenderService sms, ILogger<ClinicNotifier> logger, INoticeEventService notices = null)
        {
            _notices = notices;
            _context = context;
            _push = push;
            _sms = sms;
            _logger = logger;
        }

        private sealed record ReserveInfo(
            long Id, long ClinicId, string ClinicName, long OwnerId, string OwnerMobile, long BookerId, string BookerFirstName,
            string BookerMobile, string PetName, DateTime DoDate, string ServiceName, int Mode, long? AssigneeUserId, string BookerName);

        public async Task ClinicDecidedAsync(long clinicId, bool approved, string reason)
        {
            await SafeAsync("clinic decision", async () =>
            {
                var clinic = await _context.Clinics.AsNoTracking().Where(g => g.Id == clinicId)
                    .Select(g => new { g.Name, g.OwnerId, g.Owner.Mobile }).FirstOrDefaultAsync();
                if (clinic == null)
                    return;
                var name = Rules.SmsText(clinic.Name);
                await _push.SendPushAsync(approved ? PushTypeEnum.PushClinicApproved : PushTypeEnum.PushClinicRejected,
                    clinic.OwnerId, token1: clinic.Name, token2: reason);
            });
        }

        public async Task ReservePaidAsync(long reserveId)
        {
            await SafeAsync("reserve paid", async () =>
            {
                var r = await LoadAsync(reserveId);
                if (r == null)
                    return;
                await Application.Services.Setting.SmsSrv.AdminRegistrationSms.QueueReservationAsync(
                    _context, _logger, MessageTypeEnum.AdminNewClinicReserve, r.Id);
                await ReservationAdminPush.SendAsync(_context, _push, _logger,
                    PushTypeEnum.PushRegisterReserveAdmin, r.Id, r.ServiceName, r.BookerName, r.ClinicName);
                await VenueReserveAdminNotice.CreateAsync(_notices, _logger, "Clinic", r.Id, r.BookerId, r.BookerName, r.ClinicName, r.DoDate);
                await _push.SendPushAsync(PushTypeEnum.PushClinicReserveApprovalRequired, r.OwnerId,
                    token1: r.ClinicName, token2: r.PetName, token3: r.Id.ToString());
                await _sms.SendMessageAsync(MessageTypeEnum.ServiceReserveForUser, r.BookerMobile, null,
                    token1: r.ServiceName);
                await _sms.SendMessageAsync(MessageTypeEnum.ServiceReserveForProvider, r.OwnerMobile, null,
                    token1: r.ServiceName, token2: r.BookerFirstName);

                // رزرو آنلاین: دو یادآور زمان‌بندی‌شده (۱۰ دقیقه قبل و سر ساعت) برای پزشک/کلینیک
                if (r.Mode == (int)Entities.Entities.ClinicField.ClinicServiceModeEnum.Online)
                {
                    var targetUserId = r.AssigneeUserId ?? r.OwnerId;
                    await _push.SendPushAsync(PushTypeEnum.PushClinicOnlineReserveReminderBefore, targetUserId,
                        token1: r.BookerName, token2: r.ServiceName, token3: r.ClinicName, token4: r.Id.ToString(),
                        sendDate: ClinicReserveReminders.BeforeAt(r.DoDate));
                    await _push.SendPushAsync(PushTypeEnum.PushClinicOnlineReserveReminderAtTime, targetUserId,
                        token1: r.BookerName, token2: r.ServiceName, token3: r.ClinicName, token4: r.Id.ToString(),
                        sendDate: r.DoDate);
                }
            });
        }

        public async Task ReserveApprovedAsync(long reserveId)
        {
            await SafeAsync("reserve approved", async () =>
            {
                var r = await LoadAsync(reserveId);
                if (r == null)
                    return;
                await _push.SendPushAsync(PushTypeEnum.PushClinicReserveApproved, r.BookerId,
                    token1: r.ClinicName, token2: r.PetName, token3: r.Id.ToString());
            });
        }

        public async Task ReserveRejectedAsync(long reserveId, string reason)
        {
            await SafeAsync("reserve rejected", async () =>
            {
                var r = await LoadAsync(reserveId);
                if (r == null)
                    return;
                await _push.SendPushAsync(PushTypeEnum.PushClinicReserveRejected, r.BookerId,
                    token1: r.ClinicName, token2: reason, token3: r.Id.ToString());
            });
        }

        public async Task ReserveExpiredAsync(long reserveId)
        {
            await SafeAsync("reserve expired", async () =>
            {
                var r = await LoadAsync(reserveId);
                if (r == null)
                    return;
                await _push.SendPushAsync(PushTypeEnum.PushClinicReserveExpired, r.BookerId, token1: r.ClinicName, token3: r.Id.ToString());
            });
        }

        public async Task ReserveCancelledByBookerAsync(long reserveId)
        {
            await SafeAsync("reserve cancelled by booker", async () =>
            {
                var r = await LoadAsync(reserveId);
                if (r == null)
                    return;
                await _push.SendPushAsync(PushTypeEnum.PushClinicReserveCancelledByBooker, r.OwnerId,
                    token1: r.PetName, token2: r.DoDate.ToJalaliDateTime(), token3: r.Id.ToString());
            });
        }

        public async Task ReserveCancelledByAdminAsync(long reserveId, string reason)
        {
            await SafeAsync("reserve cancelled by admin", async () =>
            {
                var r = await LoadAsync(reserveId);
                if (r == null)
                    return;
                await _push.SendPushAsync(PushTypeEnum.PushClinicReserveCancelledByAdmin, r.BookerId,
                    token1: r.ClinicName, token2: reason, token3: r.Id.ToString());
            });
        }

        public async Task ReserveRescheduledAsync(long reserveId, bool byOwner, DateTime oldDoDate)
        {
            await SafeAsync("reserve rescheduled", async () =>
            {
                var r = await LoadAsync(reserveId);
                if (r == null)
                    return;
                var date = Rules.JalaliDate(r.DoDate);
                await _push.SendPushAsync(PushTypeEnum.PushClinicReserveRescheduled, r.BookerId,
                    token1: r.ClinicName, token2: date, token3: Rules.Time(r.DoDate));
                await _sms.SendMessageAsync(MessageTypeEnum.ServiceReserveRescheduledUser, r.BookerMobile, null,
                    token1: Rules.SmsText(r.ClinicName), token2: Rules.JalaliDate(oldDoDate), token3: date,
                    token4: Rules.SmsTime(r.DoDate),
                    token5: Rules.SmsText(byOwner ? Resource.Notification.ClinicRescheduleReasonByOwner : Resource.Notification.ClinicRescheduleReasonBySupport));
                // وقتی خود کلینیک زمان را عوض کرده، به خودش خبر نمی‌دهیم؛ فقط اگر ادمین عوض کرده.
                if (!byOwner)
                {
                    await _push.SendPushAsync(PushTypeEnum.PushClinicReserveRescheduledForClinic, r.OwnerId,
                        token1: r.PetName, token2: date, token3: Rules.Time(r.DoDate));
                }
            });
        }

        public async Task TripRescheduledForDriverAsync(long reserveId, long tripId)
        {
            await SafeAsync("trip rescheduled for driver", async () =>
            {
                var trip = await _context.Trips.AsNoTracking().Include(t => t.Driver)
                    .FirstOrDefaultAsync(t => t.Id == tripId && t.ClinicReserveId == reserveId);
                if (trip?.Driver == null || !trip.ScheduledDepartureAt.HasValue)
                    return;
                var reserveCode = await _context.ClinicReserves.Where(r => r.Id == reserveId).Select(r => r.ReserveCode).FirstOrDefaultAsync();
                var departure = trip.ScheduledDepartureAt.Value;
                var date = Rules.JalaliDate(departure);
                await _sms.SendMessageAsync(MessageTypeEnum.ServiceReserveRescheduledDriver, trip.Driver.Phone, null,
                    token1: date, token2: Rules.SmsTime(departure), token3: reserveCode ?? ReservationPublicCode.Missing);
                await _push.SendPushAsync(PushTypeEnum.PushServiceReserveRescheduledDriver, trip.Driver.OwnerId,
                    token1: date, token2: Rules.Time(departure), token3: reserveCode ?? ReservationPublicCode.Missing, token5: reserveId.ToString());
            });
        }

        public async Task StaffInvitedAsync(long clinicId, long userId)
        {
            await SafeAsync("staff invite", async () =>
            {
                var clinicName = await _context.Clinics.AsNoTracking().Where(g => g.Id == clinicId).Select(g => g.Name).FirstOrDefaultAsync();
                var user = await _context.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => new { u.FirstName, u.Mobile }).FirstOrDefaultAsync();
                if (clinicName == null || user == null)
                    return;
                await _push.SendPushAsync(PushTypeEnum.PushClinicStaffInvite, userId, token1: clinicName);
            });
        }

        public async Task ReserveAssignedAsync(long reserveId)
        {
            await SafeAsync(nameof(ReserveAssignedAsync), async () =>
            {
                var r = await _context.ClinicReserves.AsNoTracking().Where(x => x.Id == reserveId)
                    .Select(x => new { x.AssigneeUserId, ServiceName = x.ClinicService.Assistance.Name, BookerName = (x.Booker.FirstName + " " + x.Booker.LastName).Trim() })
                    .FirstOrDefaultAsync();
                if (r?.AssigneeUserId == null)
                    return;
                await _push.SendPushAsync(PushTypeEnum.PushVenueReserveAssigned, r.AssigneeUserId.Value,
                    token1: r.ServiceName, token2: r.BookerName);
            });
        }

        private Task<ReserveInfo> LoadAsync(long reserveId) =>
            _context.ClinicReserves.AsNoTracking().Where(r => r.Id == reserveId)
                .Select(r => new ReserveInfo(
                    r.Id, r.ClinicId, r.Clinic.Name, r.Clinic.OwnerId, r.Clinic.Owner.Mobile, r.BookerId,
                    r.Booker.FirstName, r.Booker.Mobile, r.UserPet.Name, r.DoDate, r.ClinicService.Assistance.Name,
                    r.Mode, r.AssigneeUserId, (r.Booker.FirstName + " " + r.Booker.LastName).Trim()))
                .FirstOrDefaultAsync();

        private async Task SafeAsync(string name, Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Clinic notification {Name} failed.", name);
            }
        }

        private static class Rules
        {
            public static string SmsText(string value) => ReservationScheduleRules.SmsText(value);
            public static string JalaliDate(DateTime date) => ReservationScheduleRules.JalaliDate(date);
            public static string SmsTime(DateTime date) => ReservationScheduleRules.SmsTime(date);
            public static string Time(DateTime date) => ReservationScheduleRules.Time(date);
        }
    }
}
