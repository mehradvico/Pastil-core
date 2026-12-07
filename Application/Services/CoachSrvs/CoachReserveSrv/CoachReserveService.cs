using Application.Common.Helpers;
using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Services.Accounting.ScoreTransactionSrv.Iface;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Application.Services.ReserveDebtSrv;
using Application.Services.ReserveCompleteSrv;
using Application.Services.ReservationAutomationSrv;
using Application.Services.ReserveRescheduleSrv;
using Application.Services.CoachSrvs.CoachReserveSrv.Dto;
using Application.Services.CoachSrvs.CoachReserveSrv.Iface;
using Application.Services.Order.PaymentSrv;
using Application.Services.Order.RebateSrv;
using Application.Services.Order.RebateSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Entities.Entities.CoachField;
using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.CoachSrvs.CoachReserveSrv
{
    public partial class CoachReserveService : ICoachReserveService
    {
        private readonly IDataBaseContext _context;
        private readonly IWalletService _walletService;
        private readonly IRebateService _rebateService;
        private readonly ICoachNotifier _notifier;
        private readonly IScoreTransactionService _scoreService;
        private readonly IClubPointIntegrationService _clubPoints;
        private readonly ILogger<CoachReserveService> _logger;
        private readonly IReserveDebtService _debtService;
        private readonly ReserveCompletionPackages _completionPackages;
        private readonly ReservationAutomationService _reservationAutomation;
        private readonly VenueRescheduleWorkflow<CoachReserveVDto> _reschedule;

        public CoachReserveService(
            IDataBaseContext context,
            IWalletService walletService,
            IRebateService rebateService,
            ICoachNotifier notifier,
            IScoreTransactionService scoreService,
            IClubPointIntegrationService clubPoints,
            ILogger<CoachReserveService> logger,
            ReservationAutomationService reservationAutomation,
            IReserveDebtService debtService = null, ReserveCompletionPackages completionPackages = null)
        {
            _context = context;
            _walletService = walletService;
            _rebateService = rebateService;
            _notifier = notifier;
            _scoreService = scoreService;
            _clubPoints = clubPoints;
            _logger = logger;
            _debtService = debtService;
            _completionPackages = completionPackages;
            _reservationAutomation = reservationAutomation;
            _reschedule = new(context, "coach", CoachReserveRules.MinLead,
                new(Resource.Notification.CoachReserveRescheduleNotAllowed, Resource.Notification.CoachReserveRescheduleSameTime,
                    Resource.Notification.CoachReserveTimeInPast), LoadRescheduleBookingAsync, FindAsync, logger);
        }

        // ------------------------------------------------------------------ قیمت و زمان‌های آزاد

        public Task<BaseResultDto<CoachReserveQuoteDto>> QuoteAsync(long packageId, int mode) =>
            QuoteAsync(new[] { packageId }, mode);

        public async Task<BaseResultDto<CoachReserveQuoteDto>> QuoteAsync(IReadOnlyList<long> packageIds, int mode)
        {
            var (set, error) = await BuildSetAsync(packageIds, null, mode);
            if (error != null)
                return new BaseResultDto<CoachReserveQuoteDto>(false, error, null);
            var modeError = ValidateOffered(set.Primary, mode);
            if (modeError != null)
                return new BaseResultDto<CoachReserveQuoteDto>(false, modeError, null);

            if (IsStay(mode, set))
            {
                var (stayPrice, stayOnline) = CoachReserveRules.BoardingAmounts(set.Packages.Select(p => (p.Price, p.PrePaymentPrice, p.DailyPrice, p.StayDays)));
                return new BaseResultDto<CoachReserveQuoteDto>(true, new CoachReserveQuoteDto
                {
                    CoachServicePackageId = set.Primary.Id,
                    PackageIds = set.Packages.Select(p => p.Id).ToList(),
                    Mode = mode,
                    PackagePrice = stayPrice,
                    Price = stayPrice,
                    OnlineAmount = stayOnline,
                    PayAtVenue = stayPrice - stayOnline,
                    StayDays = set.StayDays,
                    SessionCount = set.SessionCount,
                    BasePrice = set.Packages.Sum(p => p.Price),
                    DailyPrice = set.Packages.Sum(p => p.DailyPrice ?? 0),
                    BoardingFee = set.Packages.Sum(p => CoachReserveRules.BoardingFee(p.DailyPrice, p.StayDays)),
                    CoursePrePayment = stayOnline,
                });
            }

            var (price, online) = CoachReserveRules.Amounts(set.Packages.Select(p => (p.Price, p.PrePaymentPrice)));
            return new BaseResultDto<CoachReserveQuoteDto>(true, new CoachReserveQuoteDto
            {
                CoachServicePackageId = set.Primary.Id,
                PackageIds = set.Packages.Select(p => p.Id).ToList(),
                Mode = mode,
                PackagePrice = set.Packages.Sum(p => p.Price),
                Price = price,
                OnlineAmount = online,
                PayAtVenue = price - online,
                DurationMinutes = set.DurationMinutes,
                StayDays = set.StayDays,
                SessionCount = set.SessionCount,
            });
        }

        public async Task<BaseResultDto<CoachAvailabilityDto>> GetAvailabilityAsync(
            long coachId, DateTime date, long packageId, long? assigneeUserId, IReadOnlyList<long> extraPackageIds = null)
        {
            var (set, error) = await BuildSetAsync(new[] { packageId }.Concat(extraPackageIds ?? Array.Empty<long>()).ToList(), coachId, null);
            if (error != null)
                return new BaseResultDto<CoachAvailabilityDto>(false, error, null);
            var package = set.Primary;

            var day = date.Date;
            var duration = set.DurationMinutes;
            var result = new CoachAvailabilityDto { Date = day, DurationMinutes = duration };
            if (day < VenueBookingDates.EarliestBookingDay())
                return new BaseResultDto<CoachAvailabilityDto>(true, result);

            var weekDay = CoachReserveRules.WeekDayNumber(day);
            var rows = await _context.CoachTimes.AsNoTracking()
                .Where(t => t.CoachId == coachId && !t.Deleted && t.Active && t.WeekDay.Number == weekDay)
                .Select(t => new { t.Id, t.StartTime, t.EndTime, t.Capacity })
                .ToListAsync();
            if (rows.Count == 0)
                return new BaseResultDto<CoachAvailabilityDto>(true, result);

            var now = DateTime.Now;
            var holdFrom = now - CoachReserveRules.UnpaidHold;
            var dayEnd = day.AddDays(1);
            // پت‌های مقیم پانسیون آموزشی (DailyPrice پر) ظرفیت جداگانه دارند و نوبت‌های ساعتی را اشغال نمی‌کنند.
            var existing = await _context.CoachReserves.AsNoTracking()
                .Where(r => r.CoachId == coachId && !r.IsCancel && r.DailyPrice == null && r.DoDate < dayEnd && r.EndDate > day
                            && (r.IsReserved || r.CreateDate > holdFrom))
                .Select(r => new { r.DoDate, r.EndDate, r.AssigneeUserId })
                .ToListAsync();

            existing.AddRange(await (from s in _context.CoachTrainingSessions.AsNoTracking()
                                     join r in _context.CoachReserves on s.CoachReserveId equals r.Id
                                     where r.CoachId == coachId && r.IsReserved && !r.IsCancel && r.Status == 1 && r.DailyPrice == null && !s.Cancelled && s.CompletedAtUtc == null &&
                                         s.ScheduledAt != r.DoDate && s.ScheduledAt < dayEnd && s.ScheduledAt.AddMinutes(r.DurationMinutes) > day
                                     select new { DoDate = s.ScheduledAt, EndDate = s.ScheduledAt.AddMinutes(r.DurationMinutes), r.AssigneeUserId }).ToListAsync());

            foreach (var row in rows.OrderBy(r => r.StartTime, StringComparer.Ordinal))
            {
                if (!CoachReserveRules.TryParseTime(row.StartTime, out var rowStart) || !CoachReserveRules.TryParseTime(row.EndTime, out var rowEnd))
                    continue;
                var capacity = CoachReserveRules.EffectiveCapacity(row.Capacity, package.MaxConcurrentPets);
                for (var offset = rowStart; offset + TimeSpan.FromMinutes(duration) <= rowEnd; offset += TimeSpan.FromMinutes(CoachReserveRules.SlotStepMinutes))
                {
                    var start = day + offset;
                    var end = start.AddMinutes(duration);
                    var overlapping = existing.Where(r => CoachReserveRules.Overlaps(r.DoDate, r.EndDate, start, end)).ToList();
                    var concurrent = CoachReserveRules.MaxConcurrency(overlapping.Select(r => (r.DoDate, r.EndDate)), start, end);
                    var available = Math.Max(0, capacity - concurrent);
                    if (assigneeUserId.HasValue && overlapping.Any(r => r.AssigneeUserId == assigneeUserId))
                        available = 0;
                    result.Slots.Add(new CoachAvailabilitySlotDto
                    {
                        Time = $"{(int)offset.TotalHours:00}:{offset.Minutes:00}",
                        StartDate = start,
                        Capacity = capacity,
                        Available = available,
                    });
                }
            }
            return new BaseResultDto<CoachAvailabilityDto>(true, result);
        }

        public async Task<BaseResultDto<CoachBoardingAvailabilityDto>> GetBoardingAvailabilityAsync(long coachId, long packageId, DateTime from, int days)
        {
            const int boardingMode = (int)CoachServiceModeEnum.InPerson;
            var (set, error) = await BuildSetAsync(new[] { packageId }, coachId, boardingMode);
            if (error != null)
                return new BaseResultDto<CoachBoardingAvailabilityDto>(false, error, null);
            var package = set.Primary;
            var offered = ValidateOffered(package, boardingMode);
            if (offered != null)
                return new BaseResultDto<CoachBoardingAvailabilityDto>(false, offered, null);
            if (!IsStay(boardingMode, set))
                return new BaseResultDto<CoachBoardingAvailabilityDto>(false, Resource.Notification.CoachReservePackageNotOffered, null);

            var stayDays = set.StayDays ?? 0;
            var earliestDay = VenueBookingDates.EarliestBookingDay();
            var start = from.Date < earliestDay ? earliestDay : from.Date;
            var count = Math.Clamp(days, 1, 90);
            var end = start.AddDays(count);
            var capacity = package.BoardingCapacity;
            var result = new CoachBoardingAvailabilityDto { Capacity = capacity, StayDays = stayDays };

            var rows = await _context.CoachTimes.AsNoTracking()
                .Where(t => t.CoachId == coachId && !t.Deleted && t.Active)
                .Select(t => new { Day = t.WeekDay.Number, t.StartTime, t.EndTime }).ToListAsync();
            var holdFrom = DateTime.Now - CoachReserveRules.UnpaidHold;
            var rangeEnd = end.AddDays(stayDays);
            var stays = await _context.CoachReserves.AsNoTracking()
                .Where(r => r.CoachId == coachId && !r.IsCancel && r.DailyPrice != null && r.DoDate < rangeEnd && r.EndDate > start
                            && (r.IsReserved || r.CreateDate > holdFrom))
                .Select(r => new { r.DoDate, r.EndDate })
                .ToListAsync();
            var ranges = stays.Select(r => (r.DoDate, r.EndDate)).ToList();

            for (var day = start; day < end; day = day.AddDays(1))
            {
                var weekDay = CoachReserveRules.WeekDayNumber(day);
                var windows = rows.Where(r => r.Day == weekDay)
                    .OrderBy(r => r.StartTime, StringComparer.Ordinal)
                    .Select(r => new CoachWorkingWindowDto { Start = r.StartTime, End = r.EndTime })
                    .ToList();
                int? available = capacity > 0 ? Math.Max(0, capacity - CoachReserveRules.MaxConcurrency(ranges, day, day.AddDays(1))) : null;
                // شروع از این روز: مربی کار کند و در کل روزهای اقامت جا باشد.
                var fits = capacity <= 0 || CoachReserveRules.MaxConcurrency(ranges, day, day.AddDays(stayDays)) < capacity;
                result.Days.Add(new CoachBoardingDayDto
                {
                    Date = day,
                    Available = available,
                    CanStart = windows.Count > 0 && fits,
                    EndDate = day.AddDays(stayDays),
                    Windows = windows,
                });
            }
            return new BaseResultDto<CoachBoardingAvailabilityDto>(true, result);
        }

        /// <summary>
        /// رزرو اقامت پانسیون آموزشی؟ فقط Mode=۳۸ وقتی بسته‌ای «تعداد روز پانسیون» دارد (مربی تعیین کرده).
        /// Mode=۳۸ بدون روز = رفتار قدیمی (یک نوبت ساعتی).
        /// </summary>
        private static bool IsStay(int mode, PackageSet set) =>
            CoachReserveRules.IsBoardingMode(mode) && set.StayDays is > 0;

        // ------------------------------------------------------------------ ساخت رزرو

        public async Task<BaseResultDto<CoachReserveVDto>> CreateAsync(CoachReserveInputDto dto, long bookerId)
        {
            try
            {
                if (dto == null || dto.CoachId <= 0 || dto.CoachServicePackageId <= 0 || dto.UserPetId <= 0 || bookerId <= 0)
                    return Fail(Resource.Notification.InvalidData);

                var now = DateTime.Now;
                if (await ReserveDebtRules.IsLockedAsync(_context, bookerId, now))
                    return Fail(Resource.Notification.UnpaidDebtLocked);

                var (set, setError) = await BuildSetAsync(new[] { dto.CoachServicePackageId }.Concat(dto.ExtraPackageIds ?? new List<long>()).ToList(), dto.CoachId, dto.Mode);
                if (setError != null)
                    return Fail(setError);
                var package = set.Primary;

                var pet = await _context.UserPets.AsNoTracking()
                    .Where(p => p.Id == dto.UserPetId && p.UserId == bookerId && !p.Deleted)
                    .Select(p => new { p.Id, p.PetId, p.Size })
                    .FirstOrDefaultAsync();
                if (pet == null)
                    return Fail(Resource.Notification.CoachReservePetInvalid);

                var accepted = await _context.CoachPets.AsNoTracking()
                    .Where(p => p.CoachId == dto.CoachId && !p.Deleted).Select(p => p.PetId).ToListAsync();
                if (accepted.Count > 0 && !accepted.Contains(pet.PetId))
                    return Fail(Resource.Notification.CoachReservePetTypeNotAccepted);
                // هر بسته‌ی انتخابی باید با سایز حیوان بخواند.
                if (set.Packages.Any(p => !VenuePetSizes.Matches(p.PetSize, pet.Size)))
                    return Fail(Resource.Notification.CoachReservePetSizeMismatch);

                var modeError = await ValidateModeAsync(dto, package, bookerId);
                if (modeError != null)
                    return Fail(modeError);

                var doDate = TrimToMinute(dto.DoDate);
                if (doDate.Date < VenueBookingDates.EarliestBookingDay())
                    return Fail(Resource.Notification.VenueReserveBeforeEarliestDay);

                var boarding = IsStay(dto.Mode, set);
                int duration;
                DateTime endDate;
                int? stayDays = set.StayDays;
                double? dailyPrice = null;
                double price, online;
                if (boarding)
                {
                    // پانسیون آموزشی: کاربر فقط زمان تحویل دادن را انتخاب می‌کند؛ پایان = همان زمان + روزِ بسته.
                    endDate = doDate.AddDays(stayDays.Value);
                    duration = (int)(endDate - doDate).TotalMinutes;
                    dailyPrice = set.Packages.Sum(p => p.DailyPrice ?? 0);
                    (price, online) = CoachReserveRules.BoardingAmounts(set.Packages.Select(p => (p.Price, p.PrePaymentPrice, p.DailyPrice, p.StayDays)));
                }
                else
                {
                    duration = set.DurationMinutes;
                    endDate = doDate.AddMinutes(duration);
                    if (endDate.Date != doDate.Date)
                        return Fail(Resource.Notification.CoachReserveOutsideWorkingHours);
                    (price, online) = CoachReserveRules.Amounts(set.Packages.Select(p => (p.Price, p.PrePaymentPrice)));
                }

                var assigneeError = await ValidateAssigneeAsync(dto.AssigneeUserId, package);
                if (assigneeError != null)
                    return Fail(assigneeError);

                await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);

                await _context.AcquireTransactionLockAsync("coach-slot:" + package.CoachId);

                // نوبتِ پرداخت‌نشده‌ی قبلیِ همین کاربر برای همین پت در همین بازه، با نوبت جدید جایگزین می‌شود (کاربر پرداخت را رها کرده و دوباره می‌خواهد).
                var staleHolds = await _context.CoachReserves.AsTracking()
                    .Where(r => r.BookerId == bookerId && r.UserPetId == dto.UserPetId && !r.IsReserved && !r.IsCancel
                                && r.DoDate < endDate && r.EndDate > doDate)
                    .ToListAsync();
                foreach (var stale in staleHolds)
                {
                    stale.IsCancel = true;
                    stale.CancelDate = now;
                    stale.CancelDetail = "replaced";
                    stale.CancelledByBooker = true;
                }
                if (staleHolds.Count > 0)
                    await _context.SaveChangesAsync();

                var slot = boarding
                    ? await CheckBoardingAsync(dto.CoachId, doDate, endDate, dto.UserPetId, includeHolds: true, excludeReserveId: null, package.BoardingCapacity)
                    : await CheckSlotAsync(dto.CoachId, doDate, endDate, dto.AssigneeUserId, dto.UserPetId, includeHolds: true, excludeReserveId: null, package.MaxConcurrentPets);
                if (slot.Error != null)
                {
                    await transaction.RollbackAsync();
                    return Fail(slot.Error);
                }

                var reserve = new CoachReserve
                {
                    CoachId = dto.CoachId,
                    CoachServiceId = package.CoachServiceId,
                    CoachServicePackageId = package.Id,
                    BookerId = bookerId,
                    UserPetId = dto.UserPetId,
                    AssigneeUserId = dto.AssigneeUserId,
                    CoachTimeId = slot.CoachTimeId,
                    DoDate = doDate,
                    DurationMinutes = duration,
                    StayDays = stayDays,
                    DailyPrice = dailyPrice,
                    SessionCount = set.SessionCount,
                    EndDate = endDate,
                    Mode = dto.Mode,
                    AddressId = dto.Mode == (int)CoachServiceModeEnum.InPlace ? dto.AddressId : null,
                    BookerNote = string.IsNullOrWhiteSpace(dto.BookerNote) ? null : dto.BookerNote.Trim(),
                    PackagePrice = boarding ? price : set.Packages.Sum(p => p.Price),
                    Price = price,
                    OnlineAmount = online,
                    PaymentPrice = online,
                    Status = (int)CoachReserveStatusEnum.Registered,
                    OwnerDecision = (int)CoachReserveOwnerDecisionEnum.NotRequired,
                    CreateDate = now,
                    Items = set.Packages.Select(p => new CoachReserveItem
                    {
                        CoachServiceId = p.CoachServiceId,
                        CoachServicePackageId = p.Id,
                        PackagePrice = boarding ? CoachReserveRules.BoardingPackageAmounts(p.Price, p.PrePaymentPrice, p.DailyPrice, p.StayDays).Price : p.Price,
                        OnlineAmount = boarding
                            ? CoachReserveRules.BoardingPackageAmounts(p.Price, p.PrePaymentPrice, p.DailyPrice, p.StayDays).OnlineAmount
                            : CoachReserveRules.Deposit(p.Price, p.PrePaymentPrice),
                        DurationMinutes = boarding ? duration : CoachReserveRules.EffectiveDuration(p.DurationMinutes),
                        PackageName = p.Name,
                        CreateDate = now,
                    }).ToList(),
                };
                reserve.ReserveCode = PaymentCodeGenerator.Create(
                    PaymentCallbackTypeEnum.CoachReserve, now, await _context.GetNextBusinessCodeNumberAsync());

                var promotion = await new VenueServiceDiscounts(_context).FindAutomaticAsync(
                    ClubRewardTargetTypeEnum.Coach, reserve.CoachId,
                    reserve.Items.Select(item => (item.CoachServiceId, item.CoachServicePackageId, item.OnlineAmount)));
                reserve.RebateId = promotion.Id;
                reserve.ServiceRebateQuoted = promotion.Id.HasValue;
                reserve.RebatePrice = promotion.Amount;
                reserve.PaymentPrice = CoachReserveRules.PaymentAfterRebate(online, promotion.Amount);

                await _context.CoachReserves.AddAsync(reserve);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return (await FindAsync(reserve.Id, bookerId, null));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Creating coach reserve failed for coach {CoachId}, booker {BookerId}.", dto?.CoachId, bookerId);
                return Fail(Resource.Notification.Unsuccess);
            }
        }

        // ------------------------------------------------------------------ تغییر زمان

        public Task<BaseResultDto<CoachReserveVDto>> RescheduleAsync(long id, DateTime newDoDate, long? ownerUserId) =>
            _reschedule.ProposeAsync(id, newDoDate, ownerUserId);

        public Task<BaseResultDto<CoachReserveVDto>> DecideRescheduleAsync(long id, long proposalId, long bookerId, bool accept) =>
            _reschedule.DecideAsync(id, proposalId, bookerId, accept);

        private async Task<VenueRescheduleBooking> LoadRescheduleBookingAsync(long id)
        {
            var reserve = await _context.CoachReserves.AsNoTracking().Include(r => r.Coach).SingleOrDefaultAsync(r => r.Id == id);
            if (reserve == null)
                return null;
            await _context.AcquireTransactionLockAsync("coach-slot:" + reserve.CoachId);

            async Task<(string Error, long? SlotId)> CheckAsync(DateTime start)
            {
                var end = start.AddMinutes(reserve.DurationMinutes);
                var slot = await CheckReserveSlotAsync(reserve, start, end, includeHolds: true);
                return (slot.Error, slot.CoachTimeId);
            }

            async Task MoveAsync(DateTime start, long? slotId, DateTime now)
            {
                var end = start.AddMinutes(reserve.DurationMinutes);
                var deadline = CoachReserveRules.IsPending(reserve.OwnerDecision) ? CoachReserveRules.Deadline(now, start) : reserve.OwnerApprovalDeadline;
                await _context.CoachReserves.Where(r => r.Id == id).ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.OriginalDoDate, r => r.OriginalDoDate ?? r.DoDate)
                    .SetProperty(r => r.DoDate, start)
                    .SetProperty(r => r.EndDate, end)
                    .SetProperty(r => r.CoachTimeId, slotId)
                    .SetProperty(r => r.RescheduleCount, r => r.RescheduleCount + 1)
                    .SetProperty(r => r.LastRescheduleDate, now)
                    .SetProperty(r => r.OwnerApprovalDeadline, deadline));
                await _context.CoachTrainingSessions
                    .Where(s => s.CoachReserveId == id && s.SessionNumber == 1 && !s.Cancelled && s.CompletedAtUtc == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ScheduledAt, start).SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow));
                await CoachReserveReminders.ShiftAsync(_context, id, start);
                await Application.Services.TripSrv.TripSrv.LinkedPetResanTripHelper.RescheduleAsync(_context, PaymentCallbackTypeEnum.CoachReserve, id, start, now);
            }

            Task NotifyMovedAsync() => _notifier.ReserveRescheduledAsync(id, byOwner: true, reserve.DoDate);

            return new VenueRescheduleBooking(reserve.BookerId, reserve.DoDate,
                reserve.IsReserved && !reserve.IsCancel && reserve.DoneDate == null && reserve.Status != (int)CoachReserveStatusEnum.Complete,
                actor => Task.FromResult(reserve.Coach.OwnerId == actor), CheckAsync, MoveAsync, NotifyMovedAsync);
        }

        // ------------------------------------------------------------------ جستجو و نمایش

        public CoachReservePage Search(CoachReserveSearchInputDto input)
        {
            var query = _context.CoachReserves.AsNoTracking().AsQueryable();
            if (input.BookerId.HasValue)
                query = query.Where(r => r.BookerId == input.BookerId.Value);
            if (input.CoachId.HasValue)
                query = query.Where(r => r.CoachId == input.CoachId.Value);
            if (input.ProviderId.HasValue)
                query = query.Where(r => r.Coach.ProviderId == input.ProviderId.Value);
            if (input.OwnerUserId.HasValue)
                query = query.Where(r => r.Coach.OwnerId == input.OwnerUserId.Value);
            if (input.AssigneeUserId.HasValue)
            {
                // پنل اپراتور: فقط تا وقتی کاربر مالک یا عضو پذیرفته‌شده‌ی فعال مرکز است.
                var assignee = input.AssigneeUserId.Value;
                query = query.Where(r => r.AssigneeUserId == assignee &&
                    (r.Coach.OwnerId == assignee || r.Coach.CoachUsers.Any(u => u.UserId == assignee && !u.Deleted && u.Active && u.UserAccept == true)));
            }
            if (input.Unassigned == true)
                query = query.Where(r => r.AssigneeUserId == null);
            if (input.UserPetId.HasValue)
                query = query.Where(r => r.UserPetId == input.UserPetId.Value);
            if (input.Status.HasValue)
                query = query.Where(r => r.Status == input.Status.Value);
            if (input.OwnerDecision.HasValue)
                query = query.Where(r => r.OwnerDecision == input.OwnerDecision.Value);
            if (input.IsCancel.HasValue)
                query = query.Where(r => r.IsCancel == input.IsCancel.Value);
            if (input.OnlyPaid == true)
                query = query.Where(r => r.IsReserved);
            if (input.DateFrom.HasValue)
                query = query.Where(r => r.DoDate >= input.DateFrom.Value.Date);
            if (input.DateTo.HasValue)
            {
                var to = input.DateTo.Value.Date.AddDays(1);
                query = query.Where(r => r.DoDate < to);
            }
            if (!string.IsNullOrWhiteSpace(input.Q))
            {
                var q = input.Q.Trim();
                query = query.Where(r => r.ReserveCode == q || r.Booker.FirstName.Contains(q) || r.Booker.LastName.Contains(q) ||
                                         r.Booker.Mobile.Contains(q) || r.Coach.Name.Contains(q));
            }

            query = input.SortBy == SortEnum.Old ? query.OrderBy(r => r.Id) : query.OrderByDescending(r => r.Id);
            var total = query.Count();
            var rows = Project(query.Skip((input.PageIndex - 1) * input.PageSize).Take(input.PageSize)).ToList();
            var now = DateTime.Now;
            foreach (var row in rows)
                Finish(row, now);
            // سفر پت‌رسانِ متصل؛ مرکز (مالک/ارائه‌دهنده/پرسنل) فقط مبلغ رزرو خودش را می‌بیند.
            var hideTripAmounts = input.OwnerUserId.HasValue || input.ProviderId.HasValue || input.AssigneeUserId.HasValue;
            var linkedTrips = Application.Services.TripSrv.TripSrv.LinkedPetResanTripHelper
                .ForCoachReservesAsync(_context, rows.Select(r => r.Id)).GetAwaiter().GetResult();
            foreach (var row in rows)
            {
                if (input.BookerId.HasValue || input.AssigneeUserId.HasValue)
                {
                    row.HideCommission = true;
                    row.ProviderShare = 0;
                    row.SiteShare = 0;
                    row.CommissionPercent = 0;
                    row.Permitted = false;
                }
                row.PetResanTrip = linkedTrips.TryGetValue(row.Id, out var t) ? t : null;
                row.TotalPrice = row.PaymentPrice + (row.PetResanTrip?.Payable() ?? 0);
                if (hideTripAmounts)
                {
                    row.PetResanTrip?.HideAmounts();
                    row.TotalPrice = row.PaymentPrice;
                }
            }
            return new CoachReservePage { PageIndex = input.PageIndex, PageSize = input.PageSize, TotalCount = total, List = rows };
        }

        public async Task<BaseResultDto<CoachReserveVDto>> FindAsync(long id, long? bookerId, long? ownerUserId)
        {
            var query = _context.CoachReserves.AsNoTracking().Where(r => r.Id == id);
            if (bookerId.HasValue)
                query = query.Where(r => r.BookerId == bookerId.Value);
            if (ownerUserId.HasValue)
                query = query.Where(r => r.Coach.OwnerId == ownerUserId.Value);
            var item = await Project(query).FirstOrDefaultAsync();
            if (item == null)
                return Fail(Resource.Notification.NothingFound);
            Finish(item, DateTime.Now);
            item.PendingReschedule = await _reschedule.PendingAsync(id, item.DoDate,
                item.IsReserved && !item.IsCancel && item.DoneDate == null && item.Status != (int)CoachReserveStatusEnum.Complete);
            var trips = await Application.Services.TripSrv.TripSrv.LinkedPetResanTripHelper.ForCoachReservesAsync(_context, new[] { item.Id });
            item.PetResanTrip = trips.TryGetValue(item.Id, out var linkedTrip) ? linkedTrip : null;
            // مشتری و ادمین: رزرو + پت‌رسان (جدا و جمع). مرکز (مالک/پرسنل): فقط مبلغ رزرو خودش.
            item.TotalPrice = item.PaymentPrice + (item.PetResanTrip?.Payable() ?? 0);
            if (ownerUserId.HasValue)
            {
                item.PetResanTrip?.HideAmounts();
                item.TotalPrice = item.PaymentPrice;
            }
            if (bookerId.HasValue)
            {
                // کاربر سهم‌های حسابداری را نمی‌بیند.
                item.HideCommission = true;
                item.ProviderShare = 0;
                item.SiteShare = 0;
                item.CommissionPercent = 0;
                item.Permitted = false;
            }
            return new BaseResultDto<CoachReserveVDto>(true, item);
        }

        public async Task<BaseResultDto<CoachReserveVDto>> FindForAssigneeAsync(long id, long userId)
        {
            var allowed = await _context.CoachReserves.AsNoTracking().AnyAsync(r =>
                r.Id == id && r.IsReserved && r.AssigneeUserId == userId &&
                (r.Coach.OwnerId == userId || r.Coach.CoachUsers.Any(u => u.UserId == userId && !u.Deleted && u.Active && u.UserAccept == true)));
            if (!allowed)
                return Fail(Resource.Notification.NothingFound);
            var result = await FindAsync(id, null, null);
            if (result.IsSuccess && result.Data != null)
            {
                // پرسنل سهم‌های حسابداری مرکز را نمی‌بیند.
                result.Data.HideCommission = true;
                result.Data.ProviderShare = 0;
                result.Data.SiteShare = 0;
                result.Data.CommissionPercent = 0;
                result.Data.PetResanTrip?.HideAmounts();
                result.Data.TotalPrice = result.Data.PaymentPrice;
            }
            return result;
        }

        public async Task<BaseResultDto<CoachReserveVDto>> AssignAsync(long id, long? assigneeUserId, long? ownerUserId)
        {
            try
            {
                await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
                var reserve = await _context.CoachReserves.AsTracking()
                    .Include(r => r.Coach)
                    .FirstOrDefaultAsync(r => r.Id == id);
                if (reserve == null)
                {
                    await transaction.RollbackAsync();
                    return Fail(Resource.Notification.NothingFound);
                }
                if (ownerUserId.HasValue && reserve.Coach.OwnerId != ownerUserId.Value)
                {
                    await transaction.RollbackAsync();
                    return Fail(Resource.Notification.AccessDenied);
                }
                if (!reserve.IsReserved || reserve.IsCancel || reserve.Status == (int)CoachReserveStatusEnum.Complete)
                {
                    await transaction.RollbackAsync();
                    return Fail(Resource.Notification.VenueReserveAssignNotAllowed);
                }
                if (reserve.AssigneeUserId == assigneeUserId)
                {
                    await transaction.RollbackAsync();
                    return await FindAsync(reserve.Id, null, ownerUserId);
                }

                var error = await ValidateAssigneeAsync(assigneeUserId, reserve.CoachServiceId, reserve.CoachId);
                if (error != null)
                {
                    await transaction.RollbackAsync();
                    return Fail(error);
                }
                // مسئولِ پانسیون آموزشی کل روزها مشغول حساب نمی‌شود (هم‌زمان جلسه هم می‌گیرد)؛ فقط جلسه‌ها با هم تداخل دارند.
                if (assigneeUserId.HasValue && !reserve.DailyPrice.HasValue)
                {
                    var busy = await _context.CoachReserves.AsNoTracking().AnyAsync(r =>
                        r.Id != reserve.Id && r.AssigneeUserId == assigneeUserId && r.IsReserved && !r.IsCancel && r.DailyPrice == null &&
                        r.DoDate < reserve.EndDate && r.EndDate > reserve.DoDate);
                    if (busy)
                    {
                        await transaction.RollbackAsync();
                        return Fail(Resource.Notification.VenueReserveAssigneeBusy);
                    }
                }

                reserve.AssigneeUserId = assigneeUserId;
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                if (assigneeUserId.HasValue && assigneeUserId.Value != reserve.Coach.OwnerId)
                    await _notifier.ReserveAssignedAsync(reserve.Id);
                return await FindAsync(reserve.Id, null, ownerUserId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Assigning coach reserve {ReserveId} failed.", id);
                return Fail(Resource.Notification.Unsuccess);
            }
        }

        // ------------------------------------------------------------------ تخفیف و کیف پول

        public async Task<BaseResultDto> SetRebateCodeAsync(long id, string rebateCode, long bookerId)
        {
            if (string.IsNullOrWhiteSpace(rebateCode))
                return new BaseResultDto(false, Resource.Notification.Unsuccess);
            await using var transaction = _context.CurrentTransaction == null
                ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null;
            await _context.AcquireTransactionLockAsync($"reserve-edit:coach:{id}");
            var reserve = await _context.CoachReserves.AsTracking()
                .Include(r => r.CoachService)
                .FirstOrDefaultAsync(r => r.Id == id && r.BookerId == bookerId && !r.IsReserved && !r.IsCancel);
            if (reserve == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var locked = await GuardFinancialChangeAsync(reserve.Id);
            if (locked != null)
                return locked;

            var rebate = _rebateService.GetRebateByCodeAsync(reserve, reserve.CoachService.AssistanceId, rebateCode.Trim());
            if (!rebate.IsSuccess)
                return new BaseResultDto(false, rebate.Messages);

            if (rebate.Data.TargetType == ClubRewardTargetTypeEnum.Coach && rebate.Data.TargetId == reserve.CoachId)
            {
                var grossSiteShare = await GrossSiteShareAsync(reserve);
                var discount = Math.Min(rebate.Data.FinalPrice, reserve.OnlineAmount);
                if (!VenueFundedRebateRules.CanFund(reserve.OnlineAmount, discount, grossSiteShare, rebate.Data.SiteFundedPercent ?? 0m))
                    return new BaseResultDto(false, Resource.Notification.NotPossibleUseRebateCode);
            }

            // پایه‌ی تخفیف همان OnlineAmount سرور است؛ تخفیف از مبلغ آنلاین کم می‌شود نه از باقی‌مانده‌ی حضوری.
            reserve.RebateId = rebate.Data.Id;
            reserve.ServiceRebateQuoted = VenueServiceDiscounts.IsScoped(rebate.Data.ScopeType);
            reserve.RebatePrice = Math.Min(rebate.Data.FinalPrice, reserve.OnlineAmount);
            reserve.PaymentPrice = CoachReserveRules.PaymentAfterRebate(reserve.OnlineAmount, reserve.RebatePrice);
            if (reserve.FromWallet)
                reserve.WalletPrice = reserve.PaymentPrice;
            await _context.SaveChangesAsync();
            if (transaction != null)
                await transaction.CommitAsync();
            return new BaseResultDto(true, Resource.Notification.Success);
        }

        public async Task<BaseResultDto> ClearRebateAsync(long id, long bookerId)
        {
            await using var transaction = _context.CurrentTransaction == null
                ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null;
            await _context.AcquireTransactionLockAsync($"reserve-edit:coach:{id}");
            var reserve = await _context.CoachReserves.AsTracking()
                .FirstOrDefaultAsync(r => r.Id == id && r.BookerId == bookerId && !r.IsReserved && !r.IsCancel);
            if (reserve == null || !reserve.RebateId.HasValue)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var locked = await GuardFinancialChangeAsync(reserve.Id);
            if (locked != null)
                return locked;
            reserve.RebateId = null;
            reserve.ServiceRebateQuoted = false;
            reserve.RebatePrice = 0;
            reserve.PaymentPrice = reserve.OnlineAmount;
            if (reserve.FromWallet)
                reserve.WalletPrice = reserve.PaymentPrice;
            await _context.SaveChangesAsync();
            if (transaction != null)
                await transaction.CommitAsync();
            return new BaseResultDto(true, Resource.Notification.Success);
        }

        public async Task<BaseResultDto> SetWalletAsync(long id, bool fromWallet, long bookerId)
        {
            await using var transaction = _context.CurrentTransaction == null
                ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null;
            await _context.AcquireTransactionLockAsync($"reserve-edit:coach:{id}");
            var reserve = await _context.CoachReserves.AsTracking()
                .FirstOrDefaultAsync(r => r.Id == id && r.BookerId == bookerId);
            if (reserve == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (reserve.IsCancel)
                return new BaseResultDto(false, Resource.Notification.CoachReserveCannotCancel);
            if (reserve.IsReserved || reserve.Status != (int)CoachReserveStatusEnum.Registered)
                return new BaseResultDto(false, Resource.Notification.ThisReserveIsPaid);
            var locked = await GuardFinancialChangeAsync(reserve.Id);
            if (locked != null)
                return locked;
            reserve.FromWallet = fromWallet;
            reserve.WalletPrice = fromWallet ? reserve.PaymentPrice : 0;
            await _context.SaveChangesAsync();
            if (transaction != null)
                await transaction.CommitAsync();
            return new BaseResultDto(true, Resource.Notification.Success);
        }

        private Task<BaseResultDto> GuardFinancialChangeAsync(long reserveId) =>
            PaymentAttemptRules.GuardUserRetryAsync(
                _context, PaymentCallbackTypeEnum.CoachReserve.ToString(), reserveId.ToString(),
                Resource.Notification.PaymentReserveAlreadyPaid);

        // ------------------------------------------------------------------ پرداخت

        // از داخل PaymentService.ApplyAndMapPaymentAsync (که تراکنش Serializable باز کرده) صدا زده می‌شود؛ بیرون از آن خودمان تراکنش باز می‌کنیم.
        public async Task<BaseResultDto> CoachReservePaymentCallback(long? reserveId, bool fromWallet = false)
        {
            if (_context.CurrentTransaction != null)
                return await PaymentCallbackCoreAsync(reserveId, fromWallet);

            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            var result = await PaymentCallbackCoreAsync(reserveId, fromWallet);
            if (result.IsSuccess)
                await transaction.CommitAsync();
            else
                await transaction.RollbackAsync();
            return result;
        }

        private async Task<BaseResultDto> PaymentCallbackCoreAsync(long? reserveId, bool fromWallet)
        {
            try
            {
                var reserve = await _context.CoachReserves
                    .Include(r => r.Coach).Include(r => r.CoachService).Include(r => r.Rebate)
                    .AsTracking().FirstOrDefaultAsync(r => r.Id == reserveId);
                if (reserve == null)
                    return new BaseResultDto(false, Resource.Notification.NothingFound);
                await _context.AcquireTransactionLockAsync("coach-slot:" + reserve.CoachId);
                if (reserve.IsReserved)
                    return new BaseResultDto(true);
                if (reserve.IsCancel)
                    return new BaseResultDto(false, Resource.Notification.CoachReserveCannotCancel);

                var now = DateTime.Now;
                // بین ساخت رزرو و برگشت از درگاه ممکن است زمان نوبت گذشته باشد؛ اعمال نمی‌شود و پول درگاه به کیف پول برمی‌گردد.
                if (reserve.DoDate <= now)
                    return new BaseResultDto(false, Resource.Notification.CoachReserveDatePassed);
                if (!reserve.Coach.Active || !reserve.Coach.Approved || reserve.Coach.Deleted)
                    return new BaseResultDto(false, Resource.Notification.CoachReserveCoachUnavailable);

                // ظرفیت دوباره بررسی می‌شود (فقط رزروهای پرداخت‌شده؛ نگه‌داشت‌های موقت دیگران جلوی پرداخت موفق را نمی‌گیرند).
                var slot = await CheckReserveSlotAsync(reserve, reserve.DoDate, reserve.EndDate, includeHolds: false);
                if (slot.Error != null)
                    return new BaseResultDto(false, slot.Error);

                await ApplyCommissionAsync(reserve);
                var loyalty = Application.Services.PastilClubSrvs.LoyaltySrv.ClubPaymentAmounts.Venue(
                    reserve.Rebate, reserve.OnlineAmount, reserve.CommissionPercent, reserve.SiteShare, reserve.RebatePrice, reserve.ServiceRebateQuoted);
                await _clubPoints.CapturePaymentAsync(reserve.BookerId, ClubPointSourceTypeEnum.CoachReservation, reserve.Id.ToString(),
                    reserve.OnlineAmount, loyalty.Commission, loyalty.PastilDiscount, reserve.PaymentPrice);

                if (!fromWallet)
                {
                    reserve.FromWallet = false;
                    reserve.WalletPrice = 0;
                }

                if (fromWallet && reserve.FromWallet && reserve.WalletPrice > 0)
                {
                    var wallet = await _walletService.InsertUpdateCoachReserveAsync(new WalletDto
                    {
                        Painding = false,
                        Amount = reserve.WalletPrice,
                        UserId = reserve.BookerId,
                        CoachReserveId = reserve.Id,
                    }, true);
                    if (!wallet.IsSuccess)
                        return new BaseResultDto(false);
                }
                if (reserve.Rebate != null)
                    _rebateService.IncreaseUseCount(reserve);

                reserve.IsReserved = true;
                reserve.Status = (int)CoachReserveStatusEnum.Paid;
                reserve.PaidDate = now;
                reserve.OwnerDecision = (int)CoachReserveOwnerDecisionEnum.Pending;
                reserve.OwnerDecisionDate = null;
                reserve.OwnerDecisionReason = null;
                reserve.OwnerApprovalDeadline = CoachReserveRules.Deadline(now, reserve.DoDate);


                // امتیاز خرید (مثل پانسیون: هر ۱۰٬۰۰۰ تومان = ۱ امتیاز). نبودن ردیف نوع امتیاز نباید پرداخت را خراب کند.
                var earnedScore = Math.Floor(reserve.PaymentPrice / 10000);
                if (earnedScore > 0)
                {
                    try
                    {
                        await _scoreService.AddScoreAsync(reserve.BookerId, earnedScore, ScoreTransactionType.ScoreTransactionType_CoachReserve, reserve.Id.ToString());
                    }
                    catch (Exception scoreEx)
                    {
                        _logger.LogError(scoreEx, "Adding score for coach reserve {ReserveId} failed.", reserve.Id);
                    }
                }
                await _context.SaveChangesAsync();

                await _notifier.ReservePaidAsync(reserve.Id);
                return new BaseResultDto(true, Resource.Notification.Success);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Coach reserve payment callback failed for reserve {ReserveId}.", reserveId);
                return new BaseResultDto(false);
            }
        }

        // ------------------------------------------------------------------ تکمیل

        public async Task<BaseResultDto<CoachReserveVDto>> CompleteAsync(long id, long? userId, ReserveCompleteDto dto = null)
        {
            await using var completionTransaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await _context.AcquireTransactionLockAsync($"reserve-edit:coach:{id}");
            await _context.AcquireTransactionLockAsync($"reservation-automation:coach:{id}");
            var reserve = await _context.CoachReserves.AsNoTracking()
                .Where(r => r.Id == id)
                .Select(r => new { r.Status, r.IsReserved, r.IsCancel, r.OwnerDecision, r.DoDate, r.Price, r.OnlineAmount, r.PaymentPrice, r.SiteShare, r.CommissionPercent, r.BookerId, r.AssigneeUserId, r.Coach.OwnerId })
                .FirstOrDefaultAsync();
            if (reserve == null)
                return Fail(Resource.Notification.NothingFound);
            // فقط مالک یا پرسنلِ انتخاب‌شده‌ی همین رزرو (userId خالی = ادمین)
            if (!ReserveCompleteRules.CanComplete(userId, reserve.OwnerId, reserve.AssigneeUserId))
                return Fail(Resource.Notification.AccessDenied);
            if (reserve.Status == (int)CoachReserveStatusEnum.Complete)
                return Fail(Resource.Notification.CoachReserveAlreadyCompleted);
            if (!reserve.IsReserved || reserve.IsCancel)
                return Fail(Resource.Notification.CoachReserveNotPaid);
            if (!CoachReserveRules.CanComplete(reserve.OwnerDecision))
                return Fail(Resource.Notification.CoachReserveAwaitingOwnerApproval);
            if (userId.HasValue && !(await ReserveInvoiceAccess.CheckAsync(_context, "coach", id, userId.Value, false, default)).CanRead)
                return Fail(Resource.Notification.AccessDenied);
            if (reserve.DoDate > DateTime.Now)
                return Fail(Resource.Notification.CoachReserveNotStartedYet);

            if (dto?.PackageChanges?.HasChanges == true)
            {
                if (!dto.FinalAmount.HasValue || _completionPackages == null)
                    return Fail(Resource.Notification.InvalidData);
                var packageError = await _completionPackages.ApplyAsync("coach", id, dto.PackageChanges, userId ?? 0, !userId.HasValue);
                if (packageError != null) return Fail(packageError);
            }
            var amounts = await _context.CoachReserves.AsNoTracking().Where(r => r.Id == id)
                .Select(r => new { r.Price, r.OnlineAmount, r.PaymentPrice, r.SiteShare, r.CommissionPercent }).FirstAsync();

            // بدون بدنه = مبلغ نهایی همان قیمت و باقی‌مانده در محل دریافت شده (رفتار نسخه‌های قبلی اپ)
            if (await new Application.Services.ReservationTransferSrv.TransferSettlementService(_context).HasOutstandingAsync("coach", id))
                return Fail(Application.Services.ReservationTransferSrv.TransferSettlementService.CollectBeforeCompletion);
            var result = ReserveCompleteRules.Evaluate(amounts.Price, amounts.OnlineAmount, dto, reserve.Price);
            if (result.Error != null)
                return Fail(result.Error);
            var (providerShare, siteShare, finalCommissionPercent) = await ReserveFinalCommission.CalculateAsync(
                _context, "coach", id, result.FinalAmount, amounts.PaymentPrice,
                amounts.SiteShare, amounts.CommissionPercent);

            var now = DateTime.Now;
            // گذار اتمی: درخواست هم‌زمان دوم چیزی تغییر نمی‌دهد و «قبلاً تکمیل شده» می‌گیرد
            var completeStatus = (int)CoachReserveStatusEnum.Complete;
            var updated = await _context.CoachReserves
                .Where(r => r.Id == id && r.Status != completeStatus && r.IsReserved && !r.IsCancel)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.Status, completeStatus)
                    .SetProperty(r => r.DoneDate, (DateTime?)now)
                    .SetProperty(r => r.FinalAmount, (double?)result.FinalAmount)
                    .SetProperty(r => r.CommissionPercent, finalCommissionPercent)
                    .SetProperty(r => r.ProviderShare, providerShare)
                    .SetProperty(r => r.SiteShare, siteShare)
                    .SetProperty(r => r.FinalCommissionApplied, true)
                    .SetProperty(r => r.ReceivedAtVenue, result.ReceivedAtVenue)
                    .SetProperty(r => r.NotReceived, result.NotReceived)
                    .SetProperty(r => r.DebtAmount, result.DebtAmount)
                    .SetProperty(r => r.DebtPaidDate, (DateTime?)null)
                    .SetProperty(r => r.DebtPaidByWallet, false)
                    .SetProperty(r => r.CompleteDetail, result.Detail)
                    .SetProperty(r => r.CompletedByUserId, userId));
            if (updated == 0)
                return Fail(Resource.Notification.CoachReserveAlreadyCompleted);

            await _reservationAutomation.QueueCoachCompletionAsync(id);
            await completionTransaction.CommitAsync();
            await completionTransaction.DisposeAsync(); // post-commit debt/notification work must not join this transaction

            await SafeAsync(() => _clubPoints.CoachReserveCompletedAsync(reserve.BookerId, id), id, "club points");
            // بدهی ثبت شد: همان سیاست بدهی همراه (کسر فوری از کیف پول، job هر ۵ دقیقه، یادآوری، قفل بعد از ۷ روز)
            if (result.NotReceived && _debtService != null)
                await SafeAsync(() => _debtService.CollectForUserAsync(reserve.BookerId), id, "unpaid debt auto collect");

            var item = await Project(_context.CoachReserves.AsNoTracking().Where(r => r.Id == id)).FirstOrDefaultAsync();
            if (item != null)
            {
                Finish(item, DateTime.Now);
                if (userId.HasValue && userId.Value != reserve.OwnerId)
                {
                    item.HideCommission = true;
                    item.ProviderShare = 0;
                    item.SiteShare = 0;
                    item.CommissionPercent = 0;
                }
            }
            return new BaseResultDto<CoachReserveVDto>(true, Resource.Notification.Success, item);
        }

        // ------------------------------------------------------------------ کمکی

        private sealed record PackageSet(List<PackageInfo> Packages, PackageInfo Primary, int DurationMinutes, int? StayDays, int? SessionCount);

        /// <summary>
        /// بسته‌ی اصلی + بسته‌های اضافه‌ی یک رزرو: همه رزروشدنی، از یک مربی، حداکثر ۵ بستهٔ متفاوت (چند بسته از یک خدمت مجاز است؛ تکرار همان بسته نه)؛ مدت نوبت = بیشترین مدت بین بسته‌ها (جمع نمی‌شود) و از سقف کمتر، مگر بسته‌ها مدت اقامت (StayDays) داشته باشند.
        /// expectedCoachId پر باشد باید با مربیِ همه‌ی بسته‌ها یکی باشد.
        /// </summary>
        private async Task<(PackageSet Set, string Error)> BuildSetAsync(IReadOnlyList<long> packageIds, long? expectedCoachId, int? mode)
        {
            var requested = (packageIds ?? Array.Empty<long>()).Where(id => id > 0).ToList();
            var ids = requested.Distinct().ToList();
            // یکتایی بر اساس شناسه‌ی «بسته» است: چند بسته از یک خدمت مجاز است، ولی تکرار همان بسته رد می‌شود.
            if (ids.Count != requested.Count)
                return (null, Resource.Notification.CoachReserveDuplicateService);
            if (ids.Count == 0)
                return (null, Resource.Notification.CoachReservePackageInvalid);
            if (ids.Count > CoachReserveRules.MaxPackages)
                return (null, Resource.Notification.CoachReserveTooManyPackages);

            var packages = new List<PackageInfo>();
            foreach (var id in ids)
            {
                var package = await LoadBookablePackageAsync(id, mode);
                if (package == null || (expectedCoachId.HasValue && package.CoachId != expectedCoachId.Value))
                    return (null, Resource.Notification.CoachReservePackageInvalid);
                if (mode.HasValue && !package.OfferedInMode)
                    return (null, Resource.Notification.CoachReservePackageNotOffered);
                packages.Add(package);
            }
            if (packages.Select(p => p.CoachId).Distinct().Count() > 1)
                return (null, Resource.Notification.CoachReservePackageInvalid);
            // خدمات هم‌زمان ارائه می‌شوند: مدت نوبت = طولانی‌ترین بسته، نه جمع مدت‌ها.
            var duration = packages.Max(p => CoachReserveRules.EffectiveDuration(p.DurationMinutes));
            var stayDays = packages.Where(p => p.StayDays.HasValue).Select(p => p.StayDays).DefaultIfEmpty().Max();
            var sessions = packages.Any(p => p.SessionCount.HasValue) ? packages.Sum(p => p.SessionCount ?? 0) : (int?)null;
            // بسته‌ی دارای مدت اقامت (پانسیون آموزشی، Mode=۳۸) سقف دقیقه‌ای ندارد؛ مدتش با StayDays سنجیده می‌شود.
            var stayBased = stayDays.HasValue && (mode ?? (int)CoachServiceModeEnum.InPerson) == (int)CoachServiceModeEnum.InPerson;
            if (!stayBased && duration > CoachReserveRules.MaxTotalMinutes)
                return (null, Resource.Notification.CoachReserveTooLong);
            return (new PackageSet(packages, packages[0], duration, stayDays, sessions), null);
        }

        /// <summary>
        /// سهم هر بسته: مبلغ پرداخت‌شده بین بسته‌ها (و هزینه‌ی دریافت/تحویل) به نسبت سهمشان از مبلغ آنلاین تقسیم می‌شود و کمیسیون هر بخش
        /// با درصد خودش (خدمت، یا پیش‌فرض مربی) حساب می‌شود؛ مجموع سهم‌ها همیشه دقیقاً برابر مبلغ پرداخت است.
        /// </summary>
        private async Task ApplyCommissionAsync(CoachReserve reserve)
        {
            var items = await _context.CoachReserveItems.AsTracking()
                .Where(i => i.CoachReserveId == reserve.Id).OrderBy(i => i.Id).ToListAsync();
            if (reserve.ServiceRebateQuoted && VenueFundedRebateRules.IsFundedBy(reserve.Rebate, ClubRewardTargetTypeEnum.Coach, reserve.CoachId) &&
                VenueServiceDiscounts.IsScoped(reserve.Rebate))
            {
                // Gateway and manual payments retain the funding shares saved with the payment attempt.
                if (reserve.PaymentPrice > 0 && Math.Abs(reserve.ProviderShare + reserve.SiteShare - reserve.PaymentPrice) < 0.01)
                    return;

                var lines = new VenueServiceDiscounts(_context).Lines(reserve, items);
                var netShares = VenueServiceDiscounts.Allocate(reserve.Rebate, lines, reserve.RebatePrice);
                for (var index = 0; index < items.Count; index++)
                {
                    items[index].CommissionPercent = lines[index].CommissionPercent;
                    items[index].ProviderShare = netShares[index].Provider;
                    items[index].SiteShare = netShares[index].Site;
                }
                reserve.ProviderShare = netShares.Sum(share => share.Provider);
                reserve.SiteShare = netShares.Sum(share => share.Site);
                reserve.CommissionPercent = reserve.PaymentPrice > 0
                    ? Math.Round((decimal)reserve.SiteShare * 100m / (decimal)reserve.PaymentPrice, 2)
                    : lines[0].CommissionPercent;
                return;
            }

            var coachPercent = reserve.Coach.CommissionPercent;
            var servicePercents = await _context.CoachServices.AsNoTracking()
                .Where(s => items.Select(i => i.CoachServiceId).Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.CommissionPercent);
            var funded = VenueFundedRebateRules.IsFundedBy(reserve.Rebate, ClubRewardTargetTypeEnum.Coach, reserve.CoachId);

            if (items.Count == 0)
            {
                // رزرو قدیمیِ بدون آیتم (نباید پیش بیاید): همان قاعده‌ی تک‌خدمتی
                reserve.CommissionPercent = CoachReserveRules.ResolveCommission(reserve.CoachService.CommissionPercent, coachPercent);
                if (funded)
                {
                    var grossSite = CoachReserveRules.Split(reserve.OnlineAmount, reserve.CommissionPercent).Site;
                    (reserve.ProviderShare, reserve.SiteShare) = VenueFundedRebateRules.Split(reserve.OnlineAmount, reserve.RebatePrice, grossSite, VenueFundedRebateRules.SitePercent(reserve.Rebate));
                }
                else
                    (reserve.ProviderShare, reserve.SiteShare) = CoachReserveRules.Split(reserve.PaymentPrice, reserve.CommissionPercent);
                return;
            }

            var parts = items.Select(i => (Weight: i.OnlineAmount, Percent: CoachReserveRules.ResolveCommission(servicePercents.GetValueOrDefault(i.CoachServiceId), coachPercent))).ToList();

            var shares = funded
                ? VenueFundedRebateRules.Allocate(CoachReserveRules.AllocateCommission(reserve.OnlineAmount, parts), reserve.RebatePrice, VenueFundedRebateRules.SitePercent(reserve.Rebate))
                : CoachReserveRules.AllocateCommission(reserve.PaymentPrice, parts);
            for (var index = 0; index < items.Count; index++)
            {
                items[index].CommissionPercent = parts[index].Percent;
                items[index].ProviderShare = shares[index].Provider;
                items[index].SiteShare = shares[index].Site;
            }
            reserve.ProviderShare = shares.Sum(s => s.Provider);
            reserve.SiteShare = shares.Sum(s => s.Site);
            // درصد مؤثر کل رزرو (برای نمایش)
            reserve.CommissionPercent = reserve.PaymentPrice > 0
                ? Math.Round((decimal)reserve.SiteShare * 100m / (decimal)reserve.PaymentPrice, 2)
                : parts[0].Percent;
        }

        private async Task<double> GrossSiteShareAsync(CoachReserve reserve)
        {
            var items = await _context.CoachReserveItems.AsNoTracking()
                .Where(item => item.CoachReserveId == reserve.Id).OrderBy(item => item.Id).ToListAsync();
            var coachPercent = await _context.Coaches.AsNoTracking()
                .Where(coach => coach.Id == reserve.CoachId).Select(coach => coach.CommissionPercent).FirstAsync();
            if (items.Count == 0)
                return CoachReserveRules.Split(reserve.OnlineAmount,
                    CoachReserveRules.ResolveCommission(reserve.CoachService.CommissionPercent, coachPercent)).Site;
            var servicePercents = await _context.CoachServices.AsNoTracking()
                .Where(service => items.Select(item => item.CoachServiceId).Contains(service.Id))
                .ToDictionaryAsync(service => service.Id, service => service.CommissionPercent);
            var parts = items.Select(item => (Weight: item.OnlineAmount,
                Percent: CoachReserveRules.ResolveCommission(servicePercents.GetValueOrDefault(item.CoachServiceId), coachPercent))).ToList();
            return CoachReserveRules.AllocateCommission(reserve.OnlineAmount, parts).Sum(share => share.Site);
        }

        /// <summary>Price/PrePaymentPrice همان قیمتِ نحوه‌ی ارائه‌ی انتخاب‌شده است (بدون mode = قیمت پایه). OfferedInMode = false یعنی بسته در این حالت ارائه نمی‌شود.</summary>
        private sealed record PackageInfo(
            long Id, long CoachServiceId, long CoachId, double Price, double PrePaymentPrice, string PetSize,
            int DurationMinutes, bool ServiceAtHome, bool ServiceInPerson, bool ServiceOnline,
            int MaxConcurrentPets, long AssistanceId, long CityId, bool OfferedInMode, string Name, int? StayDays, int? SessionCount,
            int BoardingCapacity, double? DailyPrice);

        private async Task<PackageInfo> LoadBookablePackageAsync(long packageId, int? mode)
        {
            var row = await _context.CoachServicePackages.AsNoTracking()
                .Where(p => p.Id == packageId && !p.Deleted && p.Active
                            && !p.CoachService.Deleted && p.CoachService.Active && p.CoachService.Approved
                            && !p.CoachService.Coach.Deleted && p.CoachService.Coach.Active && p.CoachService.Coach.Approved)
                .Select(p => new
                {
                    p.Id, p.Name, p.CoachServiceId, CoachId = p.CoachService.CoachId, p.Price, p.PrePaymentPrice, p.PetSize,
                    p.CoachService.DurationMinutes, p.CoachService.Coach.ServiceAtHome, p.CoachService.Coach.ServiceInPerson,
                    p.CoachService.Coach.ServiceOnline, p.CoachService.Coach.MaxConcurrentPets,
                    p.CoachService.Coach.BoardingCapacity,
                    p.CoachService.AssistanceId, p.CoachService.Coach.CityId,
                    Types = p.Types.Where(x => !x.Deleted).Select(x => new { x.Mode, x.Price, x.PrePaymentPrice, x.StayDays, x.SessionCount, x.DailyPrice }).ToList(),
                })
                .FirstOrDefaultAsync();
            if (row == null)
                return null;

            var price = row.Price;
            var pre = row.PrePaymentPrice;
            var offered = true;
            int? stayDays = null;
            int? sessionCount = null;
            double? dailyPrice = null;
            if (mode.HasValue)
            {
                var modeRow = row.Types.FirstOrDefault(x => x.Mode == mode.Value);
                stayDays = modeRow?.StayDays;
                sessionCount = modeRow?.SessionCount;
                dailyPrice = CoachReserveRules.IsBoardingMode(mode.Value) ? modeRow?.DailyPrice : null;
                var types = row.Types.Select(x => (x.Mode, x.Price, x.PrePaymentPrice)).ToList();
                var resolved = CoachReserveRules.ResolveModePrice(row.Price, row.PrePaymentPrice, types, mode.Value);
                offered = resolved.HasValue;
                if (resolved.HasValue)
                    (price, pre) = resolved.Value;
            }
            else if (row.Types.Count > 0)
            {
                // بدون Mode (Availability): بیشینه‌ی اقامت بین حالت‌ها، فقط برای تصمیم سقف مدت.
                stayDays = row.Types.Max(x => x.StayDays);
            }
            return new PackageInfo(
                row.Id, row.CoachServiceId, row.CoachId, price, pre, row.PetSize, row.DurationMinutes,
                row.ServiceAtHome, row.ServiceInPerson, row.ServiceOnline, row.MaxConcurrentPets, row.AssistanceId, row.CityId, offered, row.Name,
                stayDays, sessionCount, row.BoardingCapacity, dailyPrice);
        }

        /// <summary>نحوه‌ی ارائه باید یکی از حالت‌های تعریف‌شده باشد و مربی آن را ارائه دهد. null = معتبر.</summary>
        private static string ValidateOffered(PackageInfo package, int mode)
        {
            if (!Enum.IsDefined(typeof(CoachServiceModeEnum), mode))
                return Resource.Notification.CoachReserveModeInvalid;
            return (CoachServiceModeEnum)mode switch
            {
                CoachServiceModeEnum.Online => package.ServiceOnline ? null : Resource.Notification.CoachReserveOnlineUnavailable,
                CoachServiceModeEnum.InPerson => package.ServiceInPerson ? null : Resource.Notification.CoachReserveSalonServiceUnavailable,
                _ => package.ServiceAtHome ? null : Resource.Notification.CoachReserveHomeServiceUnavailable,
            };
        }

        /// <summary>null = معتبر.</summary>
        private async Task<string> ValidateModeAsync(CoachReserveInputDto dto, PackageInfo package, long bookerId)
        {
            var offered = ValidateOffered(package, dto.Mode);
            if (offered != null)
                return offered;
            if (dto.Mode == (int)CoachServiceModeEnum.InPlace)
            {
                if (!dto.AddressId.HasValue)
                    return Resource.Notification.CoachReserveAddressRequired;
                var address = await _context.Addresses.AsNoTracking()
                    .Where(a => a.Id == dto.AddressId.Value && a.UserId == bookerId && !a.Deleted)
                    .Select(a => new { a.CityId }).FirstOrDefaultAsync();
                if (address == null)
                    return Resource.Notification.CoachReserveAddressRequired;
                var zones = await _context.CoachZones.AsNoTracking()
                    .Where(z => z.CoachId == package.CoachId && !z.Deleted).Select(z => z.CityId).ToListAsync();
                var inZone = zones.Count > 0 ? zones.Contains(address.CityId) : address.CityId == package.CityId;
                return inZone ? null : Resource.Notification.CoachReserveAddressOutOfZone;
            }
            return null;
        }

        private Task<string> ValidateAssigneeAsync(long? assigneeUserId, PackageInfo package) =>
            ValidateAssigneeAsync(assigneeUserId, package.CoachServiceId, package.CoachId);

        private async Task<string> ValidateAssigneeAsync(long? assigneeUserId, long coachServiceId, long coachId)
        {
            if (!assigneeUserId.HasValue)
                return null;
            var serviceUsers = await _context.CoachServiceUsers.AsNoTracking()
                .Where(u => u.CoachServiceId == coachServiceId && !u.Deleted && u.Active).Select(u => u.UserId).ToListAsync();
            if (serviceUsers.Count > 0)
                return serviceUsers.Contains(assigneeUserId.Value) ? null : Resource.Notification.CoachReserveAssigneeInvalid;

            var allowed = await _context.CoachUsers.AsNoTracking()
                .Where(u => u.CoachId == coachId && !u.Deleted && u.Active && u.UserAccept == true).Select(u => u.UserId).ToListAsync();
            allowed.Add(await _context.Coaches.AsNoTracking().Where(g => g.Id == coachId).Select(g => g.OwnerId).FirstAsync());
            return allowed.Contains(assigneeUserId.Value) ? null : Resource.Notification.CoachReserveAssigneeInvalid;
        }

        private sealed record SlotCheck(string Error, long? CoachTimeId, int? Available = null);

        /// <summary>
        /// ساعت کاری، ظرفیت هم‌زمان، تداخل گرومر انتخابی و تداخل خودِ پت را بررسی می‌کند.
        /// includeHolds = رزروهای پرداخت‌نشده‌ی تازه هم ظرفیت را نگه می‌دارند (فقط هنگام ساخت).
        /// </summary>
        private async Task<SlotCheck> CheckSlotAsync(
            long coachId, DateTime start, DateTime end, long? assigneeUserId, long userPetId,
            bool includeHolds, long? excludeReserveId, int coachMaxConcurrent, bool excludeAllSessions = false, bool ignoreWorkingHours = false)
        {
            var weekDay = CoachReserveRules.WeekDayNumber(start);
            var rows = await _context.CoachTimes.AsNoTracking()
                .Where(t => t.CoachId == coachId && !t.Deleted && t.Active && t.WeekDay.Number == weekDay)
                .Select(t => new { t.Id, t.StartTime, t.EndTime, t.Capacity }).ToListAsync();

            var from = start.TimeOfDay;
            var to = end.TimeOfDay;
            var row = rows.FirstOrDefault(r =>
                CoachReserveRules.TryParseTime(r.StartTime, out var s) && CoachReserveRules.TryParseTime(r.EndTime, out var e) &&
                from >= s && to <= e && end.Date == start.Date);
            if (row == null && !ignoreWorkingHours)
                return new SlotCheck(Resource.Notification.CoachReserveOutsideWorkingHours, null);

            var now = DateTime.Now;
            var holdFrom = now - CoachReserveRules.UnpaidHold;
            // پت‌های مقیم پانسیون آموزشی (DailyPrice پر) ظرفیت جداگانه دارند (CheckBoardingAsync).
            var overlapping = await _context.CoachReserves.AsNoTracking()
                .Where(r => r.CoachId == coachId && !r.IsCancel && r.DailyPrice == null && r.DoDate < end && r.EndDate > start
                            && (excludeReserveId == null || r.Id != excludeReserveId)
                            && (r.IsReserved || (includeHolds && r.CreateDate > holdFrom)))
                .Select(r => new { r.DoDate, r.EndDate, r.AssigneeUserId })
                .ToListAsync();

            overlapping.AddRange(await (from s in _context.CoachTrainingSessions.AsNoTracking()
                                        join r in _context.CoachReserves on s.CoachReserveId equals r.Id
                                        where r.CoachId == coachId && r.IsReserved && !r.IsCancel && r.Status == 1 && !s.Cancelled && s.CompletedAtUtc == null &&
                                            (r.Id != excludeReserveId || (!excludeAllSessions && s.SessionNumber != 1)) &&
                                            s.ScheduledAt != r.DoDate && s.ScheduledAt < end && s.ScheduledAt.AddMinutes(r.DurationMinutes) > start
                                        select new { DoDate = s.ScheduledAt, EndDate = s.ScheduledAt.AddMinutes(r.DurationMinutes), r.AssigneeUserId }).ToListAsync());
            var capacity = CoachReserveRules.EffectiveCapacity(row?.Capacity ?? int.MaxValue, coachMaxConcurrent);
            var concurrent = CoachReserveRules.MaxConcurrency(overlapping.Select(r => (r.DoDate, r.EndDate)), start, end);
            if (concurrent >= capacity)
                return new SlotCheck(Resource.Notification.CoachReserveSlotFull, null);
            if (assigneeUserId.HasValue && overlapping.Any(r => r.AssigneeUserId == assigneeUserId))
                return new SlotCheck(Resource.Notification.CoachReserveSlotFull, null);

            if (await PetBusyAsync(userPetId, start, end, excludeReserveId, excludeAllSessions))
                return new SlotCheck(Resource.Notification.CoachReservePetBusy, null);

            return new SlotCheck(null, row?.Id, capacity == int.MaxValue ? null : capacity - concurrent);
        }

        /// <summary>یک پت هم‌زمان در دو جا نوبت نمی‌گیرد (در هر مربیی و هر حالتی، از جمله اقامت پانسیون آموزشی؛ فقط رزروهای پرداخت‌شده).</summary>
        private async Task<bool> PetBusyAsync(long userPetId, DateTime start, DateTime end, long? excludeReserveId, bool excludeAllSessions = false) =>
            await _context.CoachReserves.AsNoTracking().AnyAsync(r =>
                r.UserPetId == userPetId && r.IsReserved && !r.IsCancel && r.DoDate < end && r.EndDate > start &&
                (excludeReserveId == null || r.Id != excludeReserveId)) ||
            await (from s in _context.CoachTrainingSessions.AsNoTracking()
                   join r in _context.CoachReserves on s.CoachReserveId equals r.Id
                   where r.UserPetId == userPetId && r.IsReserved && !r.IsCancel && r.Status == 1 && !s.Cancelled && s.CompletedAtUtc == null &&
                       (r.Id != excludeReserveId || (!excludeAllSessions && s.SessionNumber != 1)) &&
                       s.ScheduledAt != r.DoDate && s.ScheduledAt < end && s.ScheduledAt.AddMinutes(r.DurationMinutes) > start
                   select s.Id).AnyAsync();

        /// <summary>بررسی ظرفیت یک رزرو موجود (پرداخت/تغییر زمان) بر اساس حالتش. reserve.Coach باید بارگذاری شده باشد.</summary>
        private Task<SlotCheck> CheckReserveSlotAsync(CoachReserve reserve, DateTime start, DateTime end, bool includeHolds) =>
            reserve.DailyPrice.HasValue
                ? CheckBoardingAsync(reserve.CoachId, start, end, reserve.UserPetId, includeHolds, reserve.Id, reserve.Coach.BoardingCapacity)
                : CheckSlotAsync(reserve.CoachId, start, end, reserve.AssigneeUserId, reserve.UserPetId, includeHolds, reserve.Id, reserve.Coach.MaxConcurrentPets);

        /// <summary>
        /// پانسیون آموزشی: ساعت تحویل دادن داخل ساعت کاری همان روز، تعداد پت‌های مقیم هم‌زمان کمتر از ظرفیت پانسیون مربی (۰ = بدون سقف)،
        /// و پت در این بازه رزرو دیگری نداشته باشد. ظرفیت ساعتیِ جلسه‌ها درگیر نمی‌شود.
        /// </summary>
        private async Task<SlotCheck> CheckBoardingAsync(
            long coachId, DateTime start, DateTime end, long userPetId, bool includeHolds, long? excludeReserveId, int boardingCapacity, bool ignoreWorkingHours = false)
        {
            var rows = await _context.CoachTimes.AsNoTracking()
                .Where(t => t.CoachId == coachId && !t.Deleted && t.Active)
                .Select(t => new { t.Id, Day = t.WeekDay.Number, t.StartTime, t.EndTime }).ToListAsync();
            var dropDay = CoachReserveRules.WeekDayNumber(start);
            var dropRow = rows.FirstOrDefault(r => r.Day == dropDay &&
                CoachReserveRules.WithinAnyWindow(start.TimeOfDay, new[] { (r.StartTime, r.EndTime) }));
            if (dropRow == null && !ignoreWorkingHours)
                return new SlotCheck(Resource.Notification.CoachReserveOutsideWorkingHours, null);

            int? available = null;
            if (boardingCapacity > 0)
            {
                var holdFrom = DateTime.Now - CoachReserveRules.UnpaidHold;
                var stays = await _context.CoachReserves.AsNoTracking()
                    .Where(r => r.CoachId == coachId && !r.IsCancel && r.DailyPrice != null && r.DoDate < end && r.EndDate > start
                                && (excludeReserveId == null || r.Id != excludeReserveId)
                                && (r.IsReserved || (includeHolds && r.CreateDate > holdFrom)))
                    .Select(r => new { r.DoDate, r.EndDate })
                    .ToListAsync();
                available = boardingCapacity - CoachReserveRules.MaxConcurrency(stays.Select(r => (r.DoDate, r.EndDate)), start, end);
                if (available <= 0)
                    return new SlotCheck(Resource.Notification.CoachReserveBoardingFull, null);
            }

            if (await PetBusyAsync(userPetId, start, end, excludeReserveId))
                return new SlotCheck(Resource.Notification.CoachReservePetBusy, null);

            return new SlotCheck(null, dropRow?.Id, available);
        }

        private static DateTime TrimToMinute(DateTime value) =>
            new DateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0);

        private IQueryable<CoachReserveVDto> Project(IQueryable<CoachReserve> query) =>
            query.Select(r => new CoachReserveVDto
            {
                Id = r.Id,
                ReserveCode = r.ReserveCode,
                CoachId = r.CoachId,
                CoachName = r.Coach.Name,
                CoachPhone = r.Coach.Phone,
                CoachAddress = r.Coach.AddressValue,
                CoachServiceId = r.CoachServiceId,
                ServiceName = r.CoachService.Assistance.Name,
                CoachServicePackageId = r.CoachServicePackageId,
                PackageName = r.CoachServicePackage.Name,
                PackagePetSize = VenuePetSizes.ForRead(r.CoachServicePackage.PetSize),
                BookerId = r.BookerId,
                BookerName = (r.Booker.FirstName + " " + r.Booker.LastName).Trim(),
                BookerMobile = r.Booker.Mobile,
                UserPetId = r.UserPetId,
                PetName = r.UserPet.Name,
                AssigneeUserId = r.AssigneeUserId,
                AssigneeName = r.Assignee == null ? null : (r.Assignee.FirstName + " " + r.Assignee.LastName).Trim(),
                DoDate = r.DoDate,
                EndDate = r.EndDate,
                DurationMinutes = r.DurationMinutes,
                DailyPrice = r.DailyPrice,
                Mode = r.Mode,
                AddressId = r.AddressId,
                AddressValue = r.Address == null ? null : r.Address.AddressValue,
                BookerNote = r.BookerNote,
                PackagePrice = r.PackagePrice,
                Price = r.Price,
                OnlineAmount = r.OnlineAmount,
                PayAtVenue = r.Price - r.OnlineAmount,
                FromWallet = r.FromWallet,
                WalletPrice = r.WalletPrice,
                RebateId = r.RebateId,
                IsAutomaticDiscount = r.Rebate != null && r.Rebate.IsAutomatic,
                RebatePrice = r.RebatePrice,
                PaymentPrice = r.PaymentPrice,
                Status = r.Status,
                IsReserved = r.IsReserved,
                IsCancel = r.IsCancel,
                CancelDetail = r.CancelDetail,
                CancelDate = r.CancelDate,
                CancelledByBooker = r.CancelledByBooker,
                CreateDate = r.CreateDate,
                PaidDate = r.PaidDate,
                DoneDate = r.DoneDate,
                FinalAmount = r.FinalAmount ?? r.Price,
                ReceivedAtVenue = r.ReceivedAtVenue,
                NotReceived = r.NotReceived,
                CompleteDetail = r.CompleteDetail,
                CompletedAt = r.DoneDate,
                DebtAmount = r.DebtAmount,
                DebtPaidDate = r.DebtPaidDate,
                OwnerDecision = r.OwnerDecision,
                OwnerDecisionDate = r.OwnerDecisionDate,
                OwnerDecisionReason = r.OwnerDecisionReason,
                OwnerApprovalDeadline = r.OwnerApprovalDeadline,
                ProviderShare = r.Status == 2 && !r.IsCancel ? r.ProviderShare : 0,
                SiteShare = r.Status == 2 && !r.IsCancel ? r.SiteShare : 0,
                CommissionPercent = r.CommissionPercent,
                Permitted = r.Permitted,
                RescheduleCount = r.RescheduleCount,
                OriginalDoDate = r.OriginalDoDate,
                StayDays = r.StayDays,
                SessionCount = r.SessionCount,
                CallStartDate = r.CallStartDate,
                CallEndDate = r.CallEndDate,
                Items = r.Items.OrderBy(i => i.Id).Select(i => new CoachReserveItemVDto
                {
                    Id = i.Id,
                    CoachServiceId = i.CoachServiceId,
                    ServiceName = i.CoachService.Assistance.Name,
                    CoachServicePackageId = i.CoachServicePackageId,
                    PackageName = i.CoachServicePackage.Name,
                    PackagePrice = i.PackagePrice,
                    OnlineAmount = i.OnlineAmount,
                    DurationMinutes = i.DurationMinutes,
                    CommissionPercent = i.CommissionPercent,
                    ProviderShare = r.Status == 2 && !r.IsCancel ? i.ProviderShare : 0,
                    SiteShare = r.Status == 2 && !r.IsCancel ? i.SiteShare : 0,
                }).ToList(),
            });

        private static void Finish(CoachReserveVDto row, DateTime now) =>
            row.FreeCancelAvailable = row.IsReserved && !row.IsCancel && row.Status != (int)CoachReserveStatusEnum.Complete
                                      && CoachReserveRules.IsRefundableCancel(now, row.DoDate, row.DailyPrice.HasValue, row.RescheduleCount);

        private static BaseResultDto<CoachReserveVDto> Fail(string message) => new BaseResultDto<CoachReserveVDto>(false, message, null);

        private async Task SafeAsync(Func<Task> action, long reserveId, string name)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Post-commit action {Action} failed for coach reserve {ReserveId}.", name, reserveId);
            }
        }
    }
}
