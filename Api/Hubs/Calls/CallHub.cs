using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Api.Hubs
{
    /// <summary>
    /// سیگنالینگ WebRTC برای تماس فوری درون‌برنامه‌ای بین کاربر و نماینده - جریان صوت مستقیم و نظیر-به-نظیر
    /// برقرار می‌شود، این هاب فقط پیام‌های SDP/ICE را بین دو طرف رله می‌کند.
    /// </summary>
    [Authorize]
    public class CallHub : Hub
    {
        private const int MaximumSignalPayloadLength = 32 * 1024;
        private static readonly HashSet<string> AllowedSignalTypes = new(StringComparer.Ordinal)
        {
            "offer",
            "answer",
            "ice"
        };

        private readonly IDataBaseContext _context;
        private readonly CallSessionTracker _tracker;
        private readonly IPushNotificationService _pushNotificationService;
        private readonly ILogger<CallHub> _logger;
        private readonly CallWindowScheduler _windowScheduler;
        private readonly CallDurationRecorder _durationRecorder;

        public CallHub(IDataBaseContext context, CallSessionTracker tracker, IPushNotificationService pushNotificationService, ILogger<CallHub> logger, CallWindowScheduler windowScheduler, CallDurationRecorder durationRecorder)
        {
            _windowScheduler = windowScheduler;
            _durationRecorder = durationRecorder;
            _context = context;
            _tracker = tracker;
            _pushNotificationService = pushNotificationService;
            _logger = logger;
        }

        private sealed record VenueRoom(long VenueId, DateTime? ScheduledAt);

        private string GroupName(long reserveId) =>
            Context.Items.TryGetValue(reserveId, out var value) && value is VenueRoom room
                ? $"call-{reserveId}-{room.VenueId}-{room.ScheduledAt?.Ticks ?? 0}" : $"call-{reserveId}";

        private long? CurrentUserId
        {
            get
            {
                var claim = Context.User?.FindFirst("UserId")?.Value;
                return long.TryParse(claim, out var id) ? id : null;
            }
        }



        /// <summary>
        /// تماس درون‌برنامه‌ای جلسه‌ی آنلاین (بدون رزرو). سیگنالینگ از جریان مشترک تماس استفاده می‌کند؛ برای استفاده‌ی مجدد از
        /// SendSignal/EndCall و ردیاب، جلسه با کلید منفی (-sessionId) ثبت می‌شود تا با شناسه‌ی رزروها تداخل نکند.
        /// اولین نفری که وصل می‌شود (شروع‌کننده = نماینده) باعث پوش «زنگ خوردن» برای کاربر می‌شود.
        /// </summary>
        public async Task JoinSessionCall(long sessionId)
        {
            var userId = CurrentUserId;
            if (!userId.HasValue)
            {
                await Clients.Caller.SendAsync("callError", "احراز هویت نامعتبر است.");
                return;
            }

            var session = await _context.OnlineSessions
                .Include(s => s.InitiatorUser)
                .FirstOrDefaultAsync(s => s.Id == sessionId);

            if (session == null || session.EndDate.HasValue || (session.ChannelId != (int)OnlineSessionChannelEnum.InAppCall && session.ChannelId != (int)OnlineSessionChannelEnum.VideoCall))
            {
                await Clients.Caller.SendAsync("callError", "تماس یافت نشد.");
                return;
            }

            if (session.InitiatorUserId != userId.Value && session.TargetUserId != userId.Value)
            {
                await Clients.Caller.SendAsync("callError", "شما دسترسی به این تماس ندارید.");
                return;
            }

            if (session.TripId is long tripId)
            {
                var contacts = new Application.Services.TripSrv.TripSrv.TripCustomerContact(_context);
                var contact = await contacts.FindAsync(tripId, userId.Value)
                    ?? await contacts.FindAsync(tripId, userId.Value, driver: true);
                if (contact == null ||
                    !(contact.CustomerId == session.InitiatorUserId && contact.DriverUserId == session.TargetUserId ||
                      contact.DriverUserId == session.InitiatorUserId && contact.CustomerId == session.TargetUserId) ||
                    (!session.CallStartDate.HasValue && session.CreateDate <= DateTime.Now.AddMinutes(-1)) ||
                    (userId.Value == session.TargetUserId && !_tracker.IsWaiting(-sessionId, userId.Value)))
                {
                    await Clients.Caller.SendAsync("callError", "تماس برای این سفر در دسترس نیست.");
                    return;
                }
                if (contact.Until.HasValue) session.ExpireDate = contact.Until;
            }
            if (session.ExpireDate.HasValue && DateTime.Now >= session.ExpireDate.Value)
            {
                await Clients.Caller.SendAsync("callError", "زمان مشاوره به پایان رسیده است.");
                return;
            }

            var key = -sessionId;
            if (session.ExpireDate.HasValue)
                _windowScheduler.Schedule(key, session.ExpireDate.Value);
            var callerName = $"{session.InitiatorUser?.FirstName} {session.InitiatorUser?.LastName}".Trim();
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(key));
            var isVideo = session.ChannelId == (int)OnlineSessionChannelEnum.VideoCall;
            var participantCount = session.TripId.HasValue
                ? _tracker.JoinTrip(key, Context.ConnectionId, userId.Value, session.TargetUserId, callerName)
                : _tracker.Join(key, Context.ConnectionId, userId.Value, session.TargetUserId, callerName, isVideo);
            if (participantCount == 0)
            {
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(key));
                await Clients.Caller.SendAsync("callError", "تماس در این دستگاه در دسترس نیست.");
                return;
            }

            if (participantCount <= 1)
            {
                await Clients.Caller.SendAsync("waitingForPeer");

                if (userId.Value == session.InitiatorUserId)
                {
                    try
                    {
                        await _pushNotificationService.SendPushAsync(
                            isVideo ? PushTypeEnum.PushOnlineSessionVideoCallStarted : PushTypeEnum.PushOnlineSessionCallStarted,
                            session.TargetUserId,
                            token1: callerName,
                            token2: sessionId.ToString(), token3: session.TripId?.ToString());
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send online session call push for session {SessionId}.", sessionId);
                    }
                }
                return;
            }

            if (_tracker.MarkConnected(key))
                await _durationRecorder.RecordConnectedAsync(sessionId);

            await Clients.Caller.SendAsync("callConnected", true);
            await Clients.OthersInGroup(GroupName(key)).SendAsync("callConnected", false);
        }

        /// <summary>
        /// تماس درون‌برنامه‌ای رزرو کلینیک (فقط نحوه‌ی ارائه‌ی آنلاین). سیگنالینگ از جریان مشترک تماس استفاده می‌کند؛ برای استفاده‌ی مجدد از
        /// کلاینت برای SendSignal همین کلید را می‌فرستد (یا SendClinicSignal با شناسه‌ی رزرو).
        /// </summary>
        public async Task JoinClinicCall(long clinicReserveId)
        {
            var userId = CurrentUserId;
            if (!userId.HasValue)
            {
                await Clients.Caller.SendAsync("callError", "احراز هویت نامعتبر است.");
                return;
            }

            await using var tx = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await _context.AcquireTransactionLockAsync($"reserve-edit:clinic:{clinicReserveId}");
            var reserve = await _context.ClinicReserves
                .Include(r => r.Clinic)
                .AsTracking()
                .FirstOrDefaultAsync(r => r.Id == clinicReserveId && !r.IsCancel);
            if (reserve == null)
            {
                await Clients.Caller.SendAsync("callError", "رزرو یافت نشد.");
                return;
            }

            var isBooker = reserve.BookerId == userId.Value;
            var isClinicSide = reserve.Clinic.OwnerId == userId.Value || (reserve.AssigneeUserId == userId.Value && await _context.ClinicUsers.AnyAsync(member => member.ClinicId == reserve.ClinicId && member.UserId == userId.Value && !member.Deleted && member.Active && member.UserAccept == true && !member.Clinic.Deleted));
            if (!isBooker && !isClinicSide)
            {
                await Clients.Caller.SendAsync("callError", "شما دسترسی به این تماس ندارید.");
                return;
            }

            if (reserve.CallEndDate.HasValue)
            {
                await Clients.Caller.SendAsync("callError", "این تماس قبلاً پایان یافته است.");
                return;
            }

            if (!Application.Services.ClinicSrvs.ClinicCallRules.CanJoin(
                    reserve.Mode, reserve.IsReserved, reserve.IsCancel, reserve.OwnerDecision, reserve.DoDate, reserve.CallEndDate, DateTime.Now))
            {
                await Clients.Caller.SendAsync("callError", "تماس برای این رزرو هنوز باز نیست یا رزرو آنلاین/تأییدشده نیست.");
                return;
            }

            var key = Application.Services.ClinicSrvs.ClinicCallRules.KeyFor(reserve.Id);
            Context.Items[key] = new VenueRoom(reserve.ClinicId, reserve.LastRescheduleDate);
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(key));
            var participantCount = _tracker.Join(key, Context.ConnectionId, userId.Value, reserve.BookerId, reserve.Clinic.Name);
            if (participantCount > 1 && !reserve.CallStartDate.HasValue)
            {
                reserve.CallStartDate = DateTime.Now;
                await _context.SaveChangesAsync();
            }
            await tx.CommitAsync();

            if (participantCount <= 1)
            {
                await Clients.Caller.SendAsync("waitingForPeer");

                if (!isBooker)
                {
                    try
                    {
                        await _pushNotificationService.SendPushAsync(
                            PushTypeEnum.PushClinicInAppCallStarted,
                            reserve.BookerId,
                            token1: reserve.Clinic.Name,
                            token2: reserve.Id.ToString());
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send in-app call start push for clinic reserve {ReserveId}.", reserve.Id);
                    }
                }
                return;
            }

            await Clients.Caller.SendAsync("callConnected", true);
            await Clients.OthersInGroup(GroupName(key)).SendAsync("callConnected", false);
        }

        /// <summary>سیگنال WebRTC برای تماس رزرو کلینیک با شناسه‌ی رزرو (همان SendSignal با کلید مخصوص).</summary>
        public Task SendClinicSignal(long clinicReserveId, string type, string payload) =>
            SendSignal(Application.Services.ClinicSrvs.ClinicCallRules.KeyFor(clinicReserveId), type, payload);

        /// <summary>پایان تماس رزرو کلینیک با شناسه‌ی رزرو (idempotent؛ بعد از بررسی دسترسی همیشه CallEndDate ثبت می‌شود).</summary>
        public async Task EndClinicReserveCall(long clinicReserveId)
        {
            if (clinicReserveId <= 0)
                return;

            var userId = CurrentUserId;
            if (!userId.HasValue)
            {
                await Clients.Caller.SendAsync("callError", "احراز هویت نامعتبر است.");
                return;
            }

            await using var tx = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await _context.AcquireTransactionLockAsync($"reserve-edit:clinic:{clinicReserveId}");
            var reserve = await _context.ClinicReserves.AsNoTracking()
                .Include(r => r.Clinic)
                .FirstOrDefaultAsync(r => r.Id == clinicReserveId);
            if (reserve == null)
                return;

            if (reserve.BookerId != userId.Value && reserve.Clinic.OwnerId != userId.Value && !(reserve.AssigneeUserId == userId.Value && await _context.ClinicUsers.AnyAsync(member => member.ClinicId == reserve.ClinicId && member.UserId == userId.Value && !member.Deleted && member.Active && member.UserAccept == true && !member.Clinic.Deleted)))
            {
                await Clients.Caller.SendAsync("callError", "شما دسترسی به این تماس ندارید.");
                return;
            }

            var key = Application.Services.ClinicSrvs.ClinicCallRules.KeyFor(reserve.Id);
            if (!Application.Services.ClinicSrvs.ClinicCallRules.CanJoin(reserve.Mode, reserve.IsReserved,
                reserve.IsCancel, reserve.OwnerDecision, reserve.DoDate, reserve.CallEndDate, DateTime.Now)) return;
            var room = new VenueRoom(reserve.ClinicId, reserve.LastRescheduleDate);
            if (Context.Items.TryGetValue(key, out var previous) && !room.Equals(previous)) return;
            Context.Items[key] = room;
            var result = _tracker.Leave(Context.ConnectionId);
            if (result.HasValue && result.Value.ReserveId == key)
            {
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(key));
                await Clients.OthersInGroup(GroupName(key)).SendAsync("callEnded");
            }
            else
            {
                _tracker.RemoveCall(key);
                await Clients.Group(GroupName(key)).SendAsync("callEnded");
            }

            await FinalizeCallAsync(key);
            await tx.CommitAsync();
        }

        /// <summary>
        /// تماس درون‌برنامه‌ای رزرو مربی (فقط نحوه‌ی ارائه‌ی آنلاین). سیگنالینگ از جریان مشترک تماس استفاده می‌کند؛ برای استفاده‌ی مجدد از
        /// کلاینت برای SendSignal همین کلید را می‌فرستد (یا SendCoachSignal با شناسه‌ی رزرو).
        /// </summary>
        public async Task JoinCoachCall(long coachReserveId)
        {
            var userId = CurrentUserId;
            if (!userId.HasValue)
            {
                await Clients.Caller.SendAsync("callError", "احراز هویت نامعتبر است.");
                return;
            }

            await using var tx = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await _context.AcquireTransactionLockAsync($"reserve-edit:coach:{coachReserveId}");
            var reserve = await _context.CoachReserves
                .Include(r => r.Coach)
                .AsTracking()
                .FirstOrDefaultAsync(r => r.Id == coachReserveId && !r.IsCancel);
            if (reserve == null)
            {
                await Clients.Caller.SendAsync("callError", "رزرو یافت نشد.");
                return;
            }

            var isBooker = reserve.BookerId == userId.Value;
            var isCoachSide = reserve.Coach.OwnerId == userId.Value || (reserve.AssigneeUserId == userId.Value && await _context.CoachUsers.AnyAsync(member => member.CoachId == reserve.CoachId && member.UserId == userId.Value && !member.Deleted && member.Active && member.UserAccept == true && !member.Coach.Deleted));
            if (!isBooker && !isCoachSide)
            {
                await Clients.Caller.SendAsync("callError", "شما دسترسی به این تماس ندارید.");
                return;
            }

            if (reserve.CallEndDate.HasValue)
            {
                await Clients.Caller.SendAsync("callError", "این تماس قبلاً پایان یافته است.");
                return;
            }

            if (!Application.Services.CoachSrvs.CoachCallRules.CanJoin(
                    reserve.Mode, reserve.IsReserved, reserve.IsCancel, reserve.OwnerDecision, reserve.DoDate, reserve.CallEndDate, DateTime.Now))
            {
                await Clients.Caller.SendAsync("callError", "تماس برای این رزرو هنوز باز نیست یا رزرو آنلاین/تأییدشده نیست.");
                return;
            }

            var key = Application.Services.CoachSrvs.CoachCallRules.KeyFor(reserve.Id);
            Context.Items[key] = new VenueRoom(reserve.CoachId, reserve.LastRescheduleDate);
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(key));
            var participantCount = _tracker.Join(key, Context.ConnectionId, userId.Value, reserve.BookerId, reserve.Coach.Name);
            if (participantCount > 1 && !reserve.CallStartDate.HasValue)
            {
                reserve.CallStartDate = DateTime.Now;
                await _context.SaveChangesAsync();
            }
            await tx.CommitAsync();

            if (participantCount <= 1)
            {
                await Clients.Caller.SendAsync("waitingForPeer");

                if (!isBooker)
                {
                    try
                    {
                        await _pushNotificationService.SendPushAsync(
                            PushTypeEnum.PushCoachInAppCallStarted,
                            reserve.BookerId,
                            token1: reserve.Coach.Name,
                            token2: reserve.Id.ToString());
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send in-app call start push for coach reserve {ReserveId}.", reserve.Id);
                    }
                }
                return;
            }

            await Clients.Caller.SendAsync("callConnected", true);
            await Clients.OthersInGroup(GroupName(key)).SendAsync("callConnected", false);
        }

        /// <summary>سیگنال WebRTC برای تماس رزرو مربی با شناسه‌ی رزرو (همان SendSignal با کلید مخصوص).</summary>
        public Task SendCoachSignal(long coachReserveId, string type, string payload) =>
            SendSignal(Application.Services.CoachSrvs.CoachCallRules.KeyFor(coachReserveId), type, payload);

        /// <summary>پایان تماس رزرو مربی با شناسه‌ی رزرو (idempotent؛ بعد از بررسی دسترسی همیشه CallEndDate ثبت می‌شود).</summary>
        public async Task EndCoachReserveCall(long coachReserveId)
        {
            if (coachReserveId <= 0)
                return;

            var userId = CurrentUserId;
            if (!userId.HasValue)
            {
                await Clients.Caller.SendAsync("callError", "احراز هویت نامعتبر است.");
                return;
            }

            await using var tx = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await _context.AcquireTransactionLockAsync($"reserve-edit:coach:{coachReserveId}");
            var reserve = await _context.CoachReserves.AsNoTracking()
                .Include(r => r.Coach)
                .FirstOrDefaultAsync(r => r.Id == coachReserveId);
            if (reserve == null)
                return;

            if (reserve.BookerId != userId.Value && reserve.Coach.OwnerId != userId.Value && !(reserve.AssigneeUserId == userId.Value && await _context.CoachUsers.AnyAsync(member => member.CoachId == reserve.CoachId && member.UserId == userId.Value && !member.Deleted && member.Active && member.UserAccept == true && !member.Coach.Deleted)))
            {
                await Clients.Caller.SendAsync("callError", "شما دسترسی به این تماس ندارید.");
                return;
            }

            var key = Application.Services.CoachSrvs.CoachCallRules.KeyFor(reserve.Id);
            if (!Application.Services.CoachSrvs.CoachCallRules.CanJoin(reserve.Mode, reserve.IsReserved,
                reserve.IsCancel, reserve.OwnerDecision, reserve.DoDate, reserve.CallEndDate, DateTime.Now)) return;
            var room = new VenueRoom(reserve.CoachId, reserve.LastRescheduleDate);
            if (Context.Items.TryGetValue(key, out var previous) && !room.Equals(previous)) return;
            Context.Items[key] = room;
            var result = _tracker.Leave(Context.ConnectionId);
            if (result.HasValue && result.Value.ReserveId == key)
            {
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(key));
                await Clients.OthersInGroup(GroupName(key)).SendAsync("callEnded");
            }
            else
            {
                _tracker.RemoveCall(key);
                await Clients.Group(GroupName(key)).SendAsync("callEnded");
            }

            await FinalizeCallAsync(key);
            await tx.CommitAsync();
        }

        public async Task SendSignal(long reserveId, string type, string payload)
        {
            var userId = CurrentUserId;
            if (!userId.HasValue || !_tracker.IsParticipant(reserveId, Context.ConnectionId, userId.Value))
            {
                await Clients.Caller.SendAsync("callError", "شما دسترسی به این تماس ندارید.");
                return;
            }

            if (!AllowedSignalTypes.Contains(type) ||
                string.IsNullOrWhiteSpace(payload) ||
                payload.Length > MaximumSignalPayloadLength)
            {
                await Clients.Caller.SendAsync("callError", "پیام تماس نامعتبر است.");
                return;
            }

            await Clients.OthersInGroup(GroupName(reserveId)).SendAsync("signal", type, payload);
        }

        public async Task EndCall()
        {
            var result = _tracker.Leave(Context.ConnectionId);
            if (!result.HasValue)
            {
                return;
            }

            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(result.Value.ReserveId));
            await Clients.OthersInGroup(GroupName(result.Value.ReserveId)).SendAsync("callEnded");
            await RecordSessionCallSegmentAsync(result.Value.ReserveId, result.Value.Remaining);
            await FinalizeCallAsync(result.Value.ReserveId);
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            var result = _tracker.Leave(Context.ConnectionId);
            if (result.HasValue)
            {
                await Clients.OthersInGroup(GroupName(result.Value.ReserveId)).SendAsync("callEnded");
                await RecordSessionCallSegmentAsync(result.Value.ReserveId, result.Value.Remaining);
                await FinalizeCallAsync(result.Value.ReserveId);
            }
            await base.OnDisconnectedAsync(exception);
        }

        private async Task RecordSessionCallSegmentAsync(long callKey, int remaining)
        {
            if (callKey >= 0 || remaining >= 2)
                return;

            var seconds = _tracker.TakeConnectedSeconds(callKey);
            await _durationRecorder.RecordSegmentAsync(-callKey, seconds);
        }

        private async Task FinalizeCallAsync(long reserveId)
        {
            if (reserveId < 0)
            {
                await _context.OnlineSessions.Where(s => s.Id == -reserveId && s.TripId != null && s.EndDate == null)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.EndDate, (DateTime?)DateTime.Now));
                return;
            }
            if (!Context.Items.TryGetValue(reserveId, out var value) || value is not VenueRoom room)
            {
                return;
            }

            if (Application.Services.ClinicSrvs.ClinicCallRules.IsClinicKey(reserveId))
            {
                try
                {
                    var clinicReserveId = Application.Services.ClinicSrvs.ClinicCallRules.ReserveIdOf(reserveId);
                    await _context.ClinicReserves.Where(r => r.Id == clinicReserveId && r.ClinicId == room.VenueId &&
                        r.LastRescheduleDate == room.ScheduledAt && !r.CallEndDate.HasValue && !r.IsCancel &&
                        (r.OwnerDecision == 0 || r.OwnerDecision == 2))
                        .ExecuteUpdateAsync(s => s.SetProperty(r => r.CallEndDate, DateTime.Now));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to finalize call end time for clinic call key {Key}.", reserveId);
                }
                return;
            }

            if (Application.Services.CoachSrvs.CoachCallRules.IsCoachKey(reserveId))
            {
                try
                {
                    var coachReserveId = Application.Services.CoachSrvs.CoachCallRules.ReserveIdOf(reserveId);
                    await _context.CoachReserves.Where(r => r.Id == coachReserveId && r.CoachId == room.VenueId &&
                        r.LastRescheduleDate == room.ScheduledAt && !r.CallEndDate.HasValue && !r.IsCancel &&
                        (r.OwnerDecision == 0 || r.OwnerDecision == 2))
                        .ExecuteUpdateAsync(s => s.SetProperty(r => r.CallEndDate, DateTime.Now));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to finalize call end time for coach call key {Key}.", reserveId);
                }
                return;
            }


        }
    }
}
