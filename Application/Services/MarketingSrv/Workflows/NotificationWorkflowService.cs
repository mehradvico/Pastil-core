using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Entities.Entities.NotificationWorkflowField;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv.Workflows
{
    public interface INotificationWorkflowService
    {
        Task<BaseResultDto<CoachTrainingSession>> SaveSessionAsync(long reserveId, TrainingSessionInput input, long actor, CancellationToken ct = default);
        Task<BaseResultDto<List<CoachTrainingSession>>> SessionsAsync(long reserveId, long actor, CancellationToken ct = default);
        Task<BaseResultDto<PansionStayEvent>> SaveStayEventAsync(long reserveId, StayEventInput input, long actor, CancellationToken ct = default);
        Task<BaseResultDto<List<StayEventVDto>>> StayEventsAsync(long reserveId, long actor, CancellationToken ct = default);
        Task<BaseResultDto<List<StayEventVDto>>> MyStayFeedAsync(long actor, CancellationToken ct = default);
        Task<BaseResultDto<OrderDeliveryResolution>> ResolveDeliveryAsync(string orderId, DeliveryResolutionInput input, long actor, CancellationToken ct = default);
        Task<BaseResultDto<OrderDeliveryResolution>> DeliveryResolutionAsync(string orderId, long actor, CancellationToken ct = default);
        Task<BaseResultDto<NotificationCampaign>> CreateCampaignAsync(CampaignInput input, long actor, CancellationToken ct = default);
        Task<BaseResultDto> SetCampaignActiveAsync(long id, bool active, long actor, CancellationToken ct = default);
        Task<BaseResultDto<List<NotificationCampaign>>> CampaignsAsync(long actor, CancellationToken ct = default);
    }

    public class NotificationWorkflowService : INotificationWorkflowService
    {
        private readonly IDataBaseContext _db;
        public NotificationWorkflowService(IDataBaseContext db) => _db = db;
        private static BaseResultDto<T> Fail<T>(string message) => new(false, message, default);
        private Task<bool> AdminAsync(long actor, CancellationToken ct) => _db.Users.AnyAsync(u => u.Id == actor && !u.Deleted && !u.Locked && u.RoleId == (long)RoleEnum.Admin, ct);

        private Task<bool> ProviderPermissionAsync(long? provider, long actor, bool write, string kind, CancellationToken ct) => _db.ProviderUsers.AnyAsync(u =>
            u.ProviderId == provider && u.UserId == actor && u.Active && !u.Deleted && u.UserAccept == true && u.Provider.Active && !u.Provider.Deleted &&
            _db.ProviderUserRolePermissions.Any(p => p.ProviderUserRoleId == u.ProviderUserRoleId &&
                (p.PermissionKey == kind + ".Reserve.Manage" || (!write && p.PermissionKey == kind + ".Reserve.View"))), ct);

        private async Task<bool> CoachAccessAsync(long reserveId, long actor, bool write, CancellationToken ct)
        {
            if (await AdminAsync(actor, ct)) return true;
            var r = await _db.CoachReserves.Where(x => x.Id == reserveId).Select(x => new { x.BookerId, x.AssigneeUserId, x.CoachId, x.Coach.OwnerId, x.Coach.ProviderId }).FirstOrDefaultAsync(ct);
            if (r == null) return false;
            if (!write && r.BookerId == actor) return true;
            if (r.OwnerId == actor) return true;
            if (r.AssigneeUserId == actor && await _db.CoachUsers.AnyAsync(u => u.CoachId == r.CoachId && u.UserId == actor && u.Active && !u.Deleted && u.UserAccept == true, ct)) return true;
            return r.ProviderId.HasValue && await ProviderPermissionAsync(r.ProviderId, actor, write, "Coach", ct);
        }

        private async Task<bool> PansionAccessAsync(long reserveId, long actor, bool write, CancellationToken ct)
        {
            if (await AdminAsync(actor, ct)) return true;
            var r = await _db.PansionReserves.Where(x => x.Id == reserveId).Select(x => new { x.BookerId, x.Pansion.ProviderId,
                ProviderOwner = (long?)x.Pansion.Provider.UserId }).FirstOrDefaultAsync(ct);
            if (r == null) return false;
            if (!write && r.BookerId == actor) return true;
            if (r.ProviderOwner == actor) return true;
            if (r.ProviderId.HasValue && await ProviderPermissionAsync(r.ProviderId, actor, write, "Pansion", ct)) return true;
            return false;
        }

        public async Task<BaseResultDto<CoachTrainingSession>> SaveSessionAsync(long reserveId, TrainingSessionInput input, long actor, CancellationToken ct = default)
        {
            if (input == null || input.SessionNumber < 1 || input.ScheduledAt == default || input.Completed && input.Cancelled)
                return Fail<CoachTrainingSession>("اطلاعات جلسه معتبر نیست.");
            await using var tx = await _db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await _db.AcquireTransactionLockAsync($"reserve-edit:coach:{reserveId}", cancellationToken: ct);
            if (!await CoachAccessAsync(reserveId, actor, true, ct)) return Fail<CoachTrainingSession>(Resource.Notification.AccessDenied);
            await _db.AcquireTransactionLockAsync("coach-session:" + reserveId, cancellationToken: ct);
            var r = await _db.CoachReserves.Where(r => r.Id == reserveId).Select(r => new { r.IsReserved, r.IsCancel, r.Status, r.SessionCount, r.OwnerDecision, r.DoDate }).FirstOrDefaultAsync(ct);
            if (r == null || !r.IsReserved || r.IsCancel || r.Status != 1 || r.OwnerDecision != 2 || r.SessionCount is not > 0 || input.SessionNumber > r.SessionCount ||
                input.ScheduledAt < r.DoDate || input.ScheduledAt > r.DoDate.AddYears(1) || input.Completed && input.ScheduledAt > DateTime.Now)
                return Fail<CoachTrainingSession>("جلسه باید متعلق به بسته پرداخت‌شده و تأییدشده و در بازه معتبر باشد.");
            var coachId = await _db.CoachReserves.Where(x => x.Id == reserveId).Select(x => x.CoachId).SingleAsync(ct);
            await _db.AcquireTransactionLockAsync("coach-slot:" + coachId, cancellationToken: ct);
            if (input.SessionNumber == 1 && input.ScheduledAt != r.DoDate)
                return Fail<CoachTrainingSession>("برای تغییر زمان جلسه اول از تغییر زمان رزرو استفاده کنید.");
            var row = await _db.CoachTrainingSessions.AsTracking().SingleOrDefaultAsync(s => s.CoachReserveId == reserveId && s.SessionNumber == input.SessionNumber, ct);
            if (row?.CompletedAtUtc != null && (!input.Completed || input.Cancelled || input.ScheduledAt != row.ScheduledAt))
                return Fail<CoachTrainingSession>("جلسه انجام‌شده قابل جابه‌جایی یا حذف نیست.");
            if (!input.Cancelled && !input.Completed && input.ScheduledAt > DateTime.Now &&
                !await TrainingSlotFreeAsync(reserveId, row?.Id, input.SessionNumber, input.ScheduledAt, ct))
                return Fail<CoachTrainingSession>("این زمان خارج از ساعت کاری است یا ظرفیت مربی/پت پر است.");
            if (row == null) { row = new CoachTrainingSession { CoachReserveId = reserveId, SessionNumber = input.SessionNumber }; _db.CoachTrainingSessions.Add(row); }
            row.ScheduledAt = input.ScheduledAt;
            row.Cancelled = input.Cancelled;
            if (input.Completed && row.CompletedAtUtc == null) row.CompletedAtUtc = DateTime.UtcNow;
            row.RecordedByUserId = actor;
            row.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new(true, row);
        }

        public async Task<BaseResultDto<List<CoachTrainingSession>>> SessionsAsync(long reserveId, long actor, CancellationToken ct = default)
        {
            if (!await CoachAccessAsync(reserveId, actor, false, ct)) return Fail<List<CoachTrainingSession>>(Resource.Notification.AccessDenied);
            return new(true, await _db.CoachTrainingSessions.AsNoTracking().Where(s => s.CoachReserveId == reserveId).OrderBy(s => s.SessionNumber).ToListAsync(ct));
        }

        public async Task<BaseResultDto<PansionStayEvent>> SaveStayEventAsync(long reserveId, StayEventInput input, long actor, CancellationToken ct = default)
        {
            if (input == null || !Enum.IsDefined(input.Kind) || (input.Text?.Length ?? 0) > 1000)
                return Fail<PansionStayEvent>("اطلاعات گزارش معتبر نیست.");

            if (input.Kind == PansionStayEventKind.DailyReport && (!input.PictureId.HasValue || !await _db.Pictures.AnyAsync(p => p.Id == input.PictureId &&
                (p.ContentType.StartsWith("image/") || p.Extension == ".jpg" || p.Extension == ".jpeg" || p.Extension == ".png" || p.Extension == ".webp"), ct)))
                return Fail<PansionStayEvent>("برای گزارش روزانه یک عکس معتبر لازم است.");
            var today = MarketingQuietHours.TehranNow().Date;
            await using var tx = await _db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await _db.AcquireTransactionLockAsync($"reserve-edit:pansion:{reserveId}", cancellationToken: ct);
            if (!await PansionAccessAsync(reserveId, actor, true, ct)) return Fail<PansionStayEvent>(Resource.Notification.AccessDenied);
            await _db.AcquireTransactionLockAsync("pansion-stay:" + reserveId, cancellationToken: ct);
            var r = await _db.PansionReserves.Where(r => r.Id == reserveId).Select(r => new { r.IsReserved, r.IsCancel, r.OwnerDecision, r.StatusId, r.FromDate, r.ToDate }).FirstOrDefaultAsync(ct);
            if (r == null || !r.IsReserved || r.IsCancel || r.OwnerDecision != 2 || r.StatusId != 47 || r.FromDate == null || r.ToDate == null || today < r.FromDate.Value.Date || today > r.ToDate.Value.Date)
                return Fail<PansionStayEvent>("ثبت گزارش فقط در اقامت فعال و تأییدشده ممکن است.");
            var arrival = await _db.PansionStayEvents.AsTracking().FirstOrDefaultAsync(e => e.PansionReserveId == reserveId && e.Kind == PansionStayEventKind.Arrival, ct);
            if (input.Kind == PansionStayEventKind.Arrival && arrival != null) { await tx.CommitAsync(ct); return new(true, arrival); }
            if (input.Kind == PansionStayEventKind.DailyReport && arrival == null) return Fail<PansionStayEvent>("ابتدا ورود پت را ثبت کنید.");
            var row = await _db.PansionStayEvents.AsTracking().SingleOrDefaultAsync(e => e.PansionReserveId == reserveId && e.Kind == input.Kind && e.ReportDate == today, ct);
            if (row == null) { row = new PansionStayEvent { PansionReserveId = reserveId, Kind = input.Kind, ReportDate = today, CreatedAtUtc = DateTime.UtcNow }; _db.PansionStayEvents.Add(row); }
            row.Text = input.Text?.Trim(); row.PictureId = input.Kind == PansionStayEventKind.DailyReport ? input.PictureId : null;
            row.RecordedByUserId = actor; row.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new(true, row);
        }

        public async Task<BaseResultDto<List<StayEventVDto>>> StayEventsAsync(long reserveId, long actor, CancellationToken ct = default)
        {
            if (!await PansionAccessAsync(reserveId, actor, false, ct)) return Fail<List<StayEventVDto>>(Resource.Notification.AccessDenied);
            var query = from e in _db.PansionStayEvents.AsNoTracking()
                        join reserve in _db.PansionReserves on e.PansionReserveId equals reserve.Id
                        join picture in _db.Pictures on e.PictureId equals (long?)picture.Id into pics
                        from picture in pics.DefaultIfEmpty()
                        where e.PansionReserveId == reserveId
                        orderby e.ReportDate descending, e.Id descending
                        select new StayEventVDto { Id = e.Id, ReserveId = reserve.Id, PetName = reserve.UserPet.Name, VenueName = reserve.Pansion.Name,
                            Kind = e.Kind, ReportDate = e.ReportDate, Text = e.Text, PictureId = e.PictureId,
                            PictureUrl = picture.Url, PictureGuidName = picture.GuidName, PictureExtension = picture.Extension, CreatedAtUtc = e.CreatedAtUtc };
            return new(true, await query.ToListAsync(ct));
        }

        public async Task<BaseResultDto<List<StayEventVDto>>> MyStayFeedAsync(long actor, CancellationToken ct = default)
        {
            var sinceUtc = DateTime.UtcNow.AddDays(-30);
            var query = from e in _db.PansionStayEvents.AsNoTracking()
                        join r in _db.PansionReserves on e.PansionReserveId equals r.Id
                        join picture in _db.Pictures on e.PictureId equals (long?)picture.Id into pics
                        from picture in pics.DefaultIfEmpty()
                        where r.BookerId == actor && e.CreatedAtUtc >= sinceUtc
                        orderby e.ReportDate descending, e.Id descending
                        select new StayEventVDto { Id = e.Id, ReserveId = r.Id, PetName = r.UserPet.Name, VenueName = r.Pansion.Name,
                            Kind = e.Kind, ReportDate = e.ReportDate, Text = e.Text, PictureId = e.PictureId, PictureUrl = picture.Url,
                            PictureGuidName = picture.GuidName, PictureExtension = picture.Extension, CreatedAtUtc = e.CreatedAtUtc };
            return new(true, await query.Take(100).ToListAsync(ct));
        }

        public async Task<BaseResultDto<OrderDeliveryResolution>> ResolveDeliveryAsync(string orderId, DeliveryResolutionInput input, long actor, CancellationToken ct = default)
        {
            if (!await AdminAsync(actor, ct)) return Fail<OrderDeliveryResolution>(Resource.Notification.AccessDenied);
            if (input == null || string.IsNullOrWhiteSpace(input.Result) || input.Result.Trim().Length > 500 || input.ReportedAt == default)
                return Fail<OrderDeliveryResolution>("نتیجه پیگیری و زمان گزارش الزامی است.");
            await using var tx = await _db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await _db.AcquireTransactionLockAsync("delivery-resolution:" + orderId, cancellationToken: ct);
            var order = await _db.ProductOrders.AsNoTracking().Where(o => o.Id == orderId && !o.Deleted && o.IsPaid).Select(o => new { o.UserReceived, o.UserReceivedDate }).FirstOrDefaultAsync(ct);
            if (order == null || order.UserReceived != false || order.UserReceivedDate != input.ReportedAt)
                return Fail<OrderDeliveryResolution>("گزارش جاری سفارش تغییر کرده یا گزارش باز ندارد؛ اطلاعات را تازه کنید.");
            var existing = await _db.OrderDeliveryResolutions.SingleOrDefaultAsync(r => r.ProductOrderId == orderId && r.ReportedAt == input.ReportedAt, ct);
            if (existing != null)
            {
                if (existing.Result != input.Result.Trim()) return Fail<OrderDeliveryResolution>("این گزارش قبلاً بسته شده است.");
                await tx.CommitAsync(ct); return new(true, existing);
            }
            var row = new OrderDeliveryResolution { ProductOrderId = orderId, ReportedAt = input.ReportedAt, Result = input.Result.Trim(), ResolvedByAdminId = actor, ResolvedAtUtc = DateTime.UtcNow };
            _db.OrderDeliveryResolutions.Add(row); await _db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new(true, row);
        }

        public async Task<BaseResultDto<OrderDeliveryResolution>> DeliveryResolutionAsync(string orderId, long actor, CancellationToken ct = default)
        {
            if (!await AdminAsync(actor, ct) && !await _db.ProductOrders.AnyAsync(o => o.Id == orderId && !o.Deleted && o.UserId == actor, ct)) return Fail<OrderDeliveryResolution>(Resource.Notification.AccessDenied);
            var current = await _db.ProductOrders.Where(o => o.Id == orderId && !o.Deleted).Select(o => new { o.UserReceived, o.UserReceivedDate }).FirstOrDefaultAsync(ct);
            if (current == null) return Fail<OrderDeliveryResolution>(Resource.Notification.NothingFound);
            return new(true, await _db.OrderDeliveryResolutions.AsNoTracking().Where(r => r.ProductOrderId == orderId && (current.UserReceived != false || r.ReportedAt == current.UserReceivedDate)).OrderByDescending(r => r.ResolvedAtUtc).FirstOrDefaultAsync(ct));
        }

        public async Task<BaseResultDto<NotificationCampaign>> CreateCampaignAsync(CampaignInput input, long actor, CancellationToken ct = default)
        {
            if (!await AdminAsync(actor, ct)) return Fail<NotificationCampaign>(Resource.Notification.AccessDenied);
            var error = CampaignValidation(input);
            if (error != null) return Fail<NotificationCampaign>(error);
            if (input.PetTypeId.HasValue && !await _db.Pets.AnyAsync(p => p.Id == input.PetTypeId && p.Active, ct)) return Fail<NotificationCampaign>("نوع پت معتبر نیست.");
            var key = CampaignKey(input);
            await using var tx = await _db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await _db.AcquireTransactionLockAsync("notification-campaign:" + key, cancellationToken: ct);
            if (await _db.NotificationCampaigns.AnyAsync(c => c.DeduplicationKey == key, ct)) return Fail<NotificationCampaign>("برای این فصل یا تعطیلات و مخاطب، کمپین ثبت شده است.");
            var row = new NotificationCampaign { Kind = input.Kind, DeduplicationKey = key, Title = input.Title.Trim(), Body = input.Body.Trim(),
                StartsAtUtc = input.StartsAt.UtcDateTime, EndsAtUtc = input.EndsAt.UtcDateTime, HolidayFrom = input.HolidayFrom?.Date,
                HolidayTo = input.HolidayTo?.Date, PetTypeId = input.PetTypeId, CreatedByAdminId = actor, CreatedAtUtc = DateTime.UtcNow };
            _db.NotificationCampaigns.Add(row); await _db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return new(true, row);
        }

        public async Task<BaseResultDto> SetCampaignActiveAsync(long id, bool active, long actor, CancellationToken ct = default)
        {
            if (!await AdminAsync(actor, ct)) return new(false, Resource.Notification.AccessDenied);
            var row = await _db.NotificationCampaigns.AsTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
            if (row == null || active && row.EndsAtUtc <= DateTime.UtcNow) return new(false, "کمپین وجود ندارد یا منقضی شده است.");
            row.Active = active;
            if (active) { row.ApprovedAtUtc = DateTime.UtcNow; row.ApprovedByAdminId = actor; }
            await _db.SaveChangesAsync(ct); return new(true);
        }

        public async Task<BaseResultDto<List<NotificationCampaign>>> CampaignsAsync(long actor, CancellationToken ct = default)
        {
            if (!await AdminAsync(actor, ct)) return Fail<List<NotificationCampaign>>(Resource.Notification.AccessDenied);
            return new(true, await _db.NotificationCampaigns.AsNoTracking().OrderByDescending(c => c.Id).Take(200).ToListAsync(ct));
        }

        public static string CampaignValidation(CampaignInput input)
        {
            if (input == null || !Enum.IsDefined(input.Kind) || string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 60 ||
                string.IsNullOrWhiteSpace(input.Body) || input.Body.Length > 240 || !Application.Common.Helpers.PersianPushTextHelper.ContainsPersian(input.Title) ||
                !Application.Common.Helpers.PersianPushTextHelper.ContainsPersian(input.Body) || input.EndsAt <= input.StartsAt || input.EndsAt - input.StartsAt > TimeSpan.FromDays(60))
                return "متن فارسی، عنوان و بازه معتبر کمپین الزامی است.";
            if (input.Body.Replace("{pet}", "").Contains('{') || input.Body.Replace("{pet}", "").Contains('}')) return "تنها جایگزین مجاز متن، {pet} برای نام پت است.";
            if (input.Kind == NotificationCampaignKind.BoardingHoliday && (!input.HolidayFrom.HasValue || !input.HolidayTo.HasValue || input.HolidayTo.Value.Date < input.HolidayFrom.Value.Date ||
                input.HolidayTo.Value.Date > input.HolidayFrom.Value.Date.AddDays(60) || input.EndsAt.ToOffset(TimeSpan.FromMinutes(210)).Date > input.HolidayFrom.Value.Date))
                return "بازه تعطیلات و پایان کمپین قبل از شروع سفر را مشخص کنید.";
            if (input.Kind == NotificationCampaignKind.SeasonalHealth && (!input.PetTypeId.HasValue || input.EndsAt - input.StartsAt > TimeSpan.FromDays(31)))
                return "کمپین سلامت باید نوع پت مشخص و حداکثر ۳۱ روز زمان داشته باشد.";
            if (input.Kind == NotificationCampaignKind.SeasonalHealth)
            {
                var pc = new PersianCalendar();
                var start = input.StartsAt.ToOffset(TimeSpan.FromMinutes(210)).Date;
                var end = input.EndsAt.AddTicks(-1).ToOffset(TimeSpan.FromMinutes(210)).Date;
                if (pc.GetYear(start) != pc.GetYear(end) || (pc.GetMonth(start) - 1) / 3 != (pc.GetMonth(end) - 1) / 3)
                    return "بازه کمپین سلامت باید داخل یک فصل باشد.";
            }
            return null;
        }

        public static string CampaignKey(CampaignInput input)
        {
            if (input.Kind == NotificationCampaignKind.BoardingHoliday) return $"holiday:{input.HolidayFrom:yyyyMMdd}:{input.HolidayTo:yyyyMMdd}:{input.PetTypeId ?? 0}";
            var date = input.StartsAt.ToOffset(TimeSpan.FromMinutes(210)).Date;
            var pc = new PersianCalendar();
            return $"health:{pc.GetYear(date)}:{(pc.GetMonth(date) - 1) / 3 + 1}:{input.PetTypeId}";
        }

        private async Task<bool> TrainingSlotFreeAsync(long reserveId, long? sessionId, int number, DateTime start, CancellationToken ct)
        {
            var r = await _db.CoachReserves.Where(x => x.Id == reserveId).Select(x => new { x.CoachId, x.UserPetId, x.AssigneeUserId, x.DurationMinutes, x.DailyPrice, x.Coach.MaxConcurrentPets }).SingleAsync(ct);
            if (r.DailyPrice.HasValue || r.DurationMinutes <= 0) return false;
            var end = start.AddMinutes(r.DurationMinutes);
            var weekday = Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveRules.WeekDayNumber(start);
            var rows = await _db.CoachTimes.Where(x => x.CoachId == r.CoachId && x.Active && !x.Deleted && x.WeekDay.Number == weekday).Select(x => new { x.StartTime, x.EndTime, x.Capacity }).ToListAsync(ct);
            var window = rows.FirstOrDefault(x => Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveRules.TryParseTime(x.StartTime, out var a) &&
                Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveRules.TryParseTime(x.EndTime, out var b) && start.Date == end.Date && start.TimeOfDay >= a && end.TimeOfDay <= b);
            if (window == null) return false;
            var holds = DateTime.Now - Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveRules.UnpaidHold;
            var booked = await _db.CoachReserves.Where(x => !x.IsCancel && x.DailyPrice == null && (x.IsReserved || x.CreateDate > holds) && x.DoDate < end && x.EndDate > start &&
                (x.Id != reserveId || number != 1) && (x.CoachId == r.CoachId || x.UserPetId == r.UserPetId))
                .Select(x => new { x.DoDate, x.EndDate, x.AssigneeUserId, x.UserPetId, x.CoachId }).ToListAsync(ct);
            booked.AddRange(await (from s in _db.CoachTrainingSessions
                                   join x in _db.CoachReserves on s.CoachReserveId equals x.Id
                                   where (sessionId == null || s.Id != sessionId) && !s.Cancelled && s.CompletedAtUtc == null && x.IsReserved && !x.IsCancel && x.Status == 1 &&
                                       s.ScheduledAt != x.DoDate && s.ScheduledAt < end && s.ScheduledAt.AddMinutes(x.DurationMinutes) > start && (x.CoachId == r.CoachId || x.UserPetId == r.UserPetId)
                                   select new { DoDate = s.ScheduledAt, EndDate = s.ScheduledAt.AddMinutes(x.DurationMinutes), x.AssigneeUserId, x.UserPetId, x.CoachId }).ToListAsync(ct));
            if (booked.Any(x => x.UserPetId == r.UserPetId || r.AssigneeUserId.HasValue && x.AssigneeUserId == r.AssigneeUserId)) return false;
            var capacity = Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveRules.EffectiveCapacity(window.Capacity, r.MaxConcurrentPets);
            return Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveRules.MaxConcurrency(booked.Where(x => x.CoachId == r.CoachId).Select(x => (x.DoDate, x.EndDate)), start, end) < capacity;
        }
    }
}
