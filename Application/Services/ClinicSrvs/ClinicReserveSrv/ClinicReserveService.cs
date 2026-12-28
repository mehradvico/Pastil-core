using Application.Services.VenueReservationSrv;
using Application.Services.VenueReservationSrv.Dto;
using System.Threading;
using Application.Common.Helpers;
using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Services.Accounting.ScoreTransactionSrv.Iface;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Application.Services.ReserveDebtSrv;
using Application.Services.ReserveCompleteSrv;
using Application.Services.ReserveRescheduleSrv;
using Application.Services.TripSrv.TripSrv;
using Application.Services.ClinicSrvs.ClinicReserveSrv.Dto;
using Application.Services.ClinicSrvs.ClinicReserveSrv.Iface;
using Application.Services.Order.PaymentSrv;
using Application.Services.Order.RebateSrv;
using Application.Services.Order.RebateSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ClinicSrvs.ClinicReserveSrv
{
    public partial class ClinicReserveService : IClinicReserveService
    {
        private readonly IDataBaseContext _context;
        private readonly IWalletService _walletService;
        private readonly IRebateService _rebateService;
        private readonly IClinicNotifier _notifier;
        private readonly IScoreTransactionService _scoreService;
        private readonly IClubPointIntegrationService _clubPoints;
        private readonly ILogger<ClinicReserveService> _logger;
        private readonly IReserveDebtService _debtService;
        private readonly ReserveCompletionPackages _completionPackages;
        private readonly VenueRescheduleWorkflow<ClinicReserveVDto> _reschedule;

        public ClinicReserveService(
            IDataBaseContext context,
            IWalletService walletService,
            IRebateService rebateService,
            IClinicNotifier notifier,
            IScoreTransactionService scoreService,
            IClubPointIntegrationService clubPoints,
            ILogger<ClinicReserveService> logger,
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
            _reschedule = new(context, "clinic", ClinicReserveRules.MinLead,
                new(Resource.Notification.ClinicReserveRescheduleNotAllowed, Resource.Notification.ClinicReserveRescheduleSameTime,
                    Resource.Notification.ClinicReserveTimeInPast), LoadRescheduleBookingAsync, FindAsync, logger);
        }


        public Task<BaseResultDto<ClinicReserveQuoteDto>> QuoteAsync(long packageId, int mode) =>
            QuoteAsync(new[] { packageId }, mode);

        public async Task<BaseResultDto<ClinicReserveQuoteDto>> QuoteAsync(IReadOnlyList<long> packageIds, int mode)
        {
            var (set, error) = await BuildSetAsync(packageIds, null, mode);
            if (error != null)
                return new BaseResultDto<ClinicReserveQuoteDto>(false, error, null);
            var modeError = ValidateOffered(set.Primary, mode);
            if (modeError != null)
                return new BaseResultDto<ClinicReserveQuoteDto>(false, modeError, null);

            var (price, online) = ClinicReserveRules.Amounts(set.Packages.Select(p => (p.Price, p.PrePaymentPrice)));
            return new BaseResultDto<ClinicReserveQuoteDto>(true, new ClinicReserveQuoteDto
            {
                ClinicServicePackageId = set.Primary.Id,
                PackageIds = set.Packages.Select(p => p.Id).ToList(),
                Mode = mode,
                PackagePrice = set.Packages.Sum(p => p.Price),
                Price = price,
                OnlineAmount = online,
                PayAtVenue = price - online,
                DurationMinutes = set.DurationMinutes,
            });
        }

        public async Task<BaseResultDto<ClinicAvailabilityDto>> GetAvailabilityAsync(
            long clinicId, DateTime date, long packageId, long? assigneeUserId, IReadOnlyList<long> extraPackageIds = null)
        {
            var (set, error) = await BuildSetAsync(new[] { packageId }.Concat(extraPackageIds ?? Array.Empty<long>()).ToList(), clinicId, null);
            if (error != null)
                return new BaseResultDto<ClinicAvailabilityDto>(false, error, null);
            var package = set.Primary;

            var day = date.Date;
            var duration = set.DurationMinutes;
            var result = new ClinicAvailabilityDto { Date = day, DurationMinutes = duration };
            if (day < VenueBookingDates.EarliestBookingDay(1))
                return new BaseResultDto<ClinicAvailabilityDto>(true, result);

            var weekDay = ClinicReserveRules.WeekDayNumber(day);
            var rows = await _context.ClinicTimes.AsNoTracking()
                .Where(t => t.ClinicId == clinicId && !t.Deleted && t.Active && t.WeekDay.Number == weekDay)
                .Select(t => new { t.Id, t.StartTime, t.EndTime, t.Capacity })
                .ToListAsync();
            if (rows.Count == 0)
                return new BaseResultDto<ClinicAvailabilityDto>(true, result);

            var now = DateTime.Now;
            var holdFrom = now - ClinicReserveRules.UnpaidHold;
            var dayEnd = day.AddDays(1);
            var existing = await _context.ClinicReserves.AsNoTracking()
                .Where(r => r.ClinicId == clinicId && !r.IsCancel && r.DoDate < dayEnd && r.EndDate > day
                            && (r.IsReserved || r.CreateDate > holdFrom))
                .Select(r => new { r.DoDate, r.EndDate, r.AssigneeUserId })
                .ToListAsync();

            foreach (var row in rows.OrderBy(r => r.StartTime, StringComparer.Ordinal))
            {
                if (!ClinicReserveRules.TryParseTime(row.StartTime, out var rowStart) || !ClinicReserveRules.TryParseTime(row.EndTime, out var rowEnd))
                    continue;
                var capacity = ClinicReserveRules.EffectiveCapacity(row.Capacity, package.MaxConcurrentPets);
                for (var offset = rowStart; offset + TimeSpan.FromMinutes(duration) <= rowEnd; offset += TimeSpan.FromMinutes(ClinicReserveRules.SlotStepMinutes))
                {
                    var start = day + offset;
                    var end = start.AddMinutes(duration);
                    var overlapping = existing.Where(r => ClinicReserveRules.Overlaps(r.DoDate, r.EndDate, start, end)).ToList();
                    var concurrent = ClinicReserveRules.MaxConcurrency(overlapping.Select(r => (r.DoDate, r.EndDate)), start, end);
                    var available = Math.Max(0, capacity - concurrent);
                    if (assigneeUserId.HasValue && overlapping.Any(r => r.AssigneeUserId == assigneeUserId))
                        available = 0;
                    result.Slots.Add(new ClinicAvailabilitySlotDto
                    {
                        Time = $"{(int)offset.TotalHours:00}:{offset.Minutes:00}",
                        StartDate = start,
                        Capacity = capacity,
                        Available = available,
                    });
                }
            }
            return new BaseResultDto<ClinicAvailabilityDto>(true, result);
        }


        public async Task<BaseResultDto<ClinicReserveVDto>> CreateAsync(ClinicReserveInputDto dto, long bookerId)
        {
            try
            {
                if (dto == null || dto.ClinicId <= 0 || dto.ClinicServicePackageId <= 0 || dto.UserPetId <= 0 || bookerId <= 0)
                    return Fail(Resource.Notification.InvalidData);

                var now = DateTime.Now;
                if (await ReserveDebtRules.IsLockedAsync(_context, bookerId, now))
                    return Fail(Resource.Notification.UnpaidDebtLocked);

                var (set, setError) = await BuildSetAsync(new[] { dto.ClinicServicePackageId }.Concat(dto.ExtraPackageIds ?? new List<long>()).ToList(), dto.ClinicId, dto.Mode);
                if (setError != null)
                    return Fail(setError);
                var package = set.Primary;

                var pet = await _context.UserPets.AsNoTracking()
                    .Where(p => p.Id == dto.UserPetId && p.UserId == bookerId && !p.Deleted)
                    .Select(p => new { p.Id, p.PetId, p.Size })
                    .FirstOrDefaultAsync();
                if (pet == null)
                    return Fail(Resource.Notification.ClinicReservePetInvalid);

                var accepted = await _context.ClinicPets.AsNoTracking()
                    .Where(p => p.ClinicId == dto.ClinicId && !p.Deleted).Select(p => p.PetId).ToListAsync();
                if (accepted.Count > 0 && !accepted.Contains(pet.PetId))
                    return Fail(Resource.Notification.ClinicReservePetTypeNotAccepted);
                if (set.Packages.Any(p => !VenuePetSizes.Matches(p.PetSize, pet.Size)))
                    return Fail(Resource.Notification.ClinicReservePetSizeMismatch);

                var modeError = await ValidateModeAsync(dto, package, bookerId);
                if (modeError != null)
                    return Fail(modeError);

                var doDate = new DateTime(dto.DoDate.Year, dto.DoDate.Month, dto.DoDate.Day, dto.DoDate.Hour, dto.DoDate.Minute, 0);
                if (doDate.Date < VenueBookingDates.EarliestBookingDay(1))
                    return Fail(Resource.Notification.VenueReserveFromTomorrow);
                var duration = set.DurationMinutes;
                var endDate = doDate.AddMinutes(duration);
                if (endDate.Date != doDate.Date)
                    return Fail(Resource.Notification.ClinicReserveOutsideWorkingHours);

                var assigneeError = await ValidateAssigneeAsync(dto.AssigneeUserId, package);
                if (assigneeError != null)
                    return Fail(assigneeError);

                var (price, online) = ClinicReserveRules.Amounts(set.Packages.Select(p => (p.Price, p.PrePaymentPrice)));

                await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);

                var staleHolds = await _context.ClinicReserves.AsTracking()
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

                var slot = await CheckSlotAsync(dto.ClinicId, doDate, endDate, dto.AssigneeUserId, dto.UserPetId, includeHolds: true, excludeReserveId: null, package.MaxConcurrentPets);
                if (slot.Error != null)
                {
                    await transaction.RollbackAsync();
                    return Fail(slot.Error);
                }

                var reserve = new ClinicReserve
                {
                    ClinicId = dto.ClinicId,
                    ClinicServiceId = package.ClinicServiceId,
                    ClinicServicePackageId = package.Id,
                    BookerId = bookerId,
                    UserPetId = dto.UserPetId,
                    AssigneeUserId = dto.AssigneeUserId,
                    ClinicTimeId = slot.ClinicTimeId,
                    DoDate = doDate,
                    DurationMinutes = duration,
                    EndDate = endDate,
                    Mode = dto.Mode,
                    AddressId = dto.Mode == (int)ClinicServiceModeEnum.InPlace ? dto.AddressId : null,
                    BookerNote = string.IsNullOrWhiteSpace(dto.BookerNote) ? null : dto.BookerNote.Trim(),
                    PackagePrice = set.Packages.Sum(p => p.Price),
                    Price = price,
                    OnlineAmount = online,
                    PaymentPrice = online,
                    Status = (int)ClinicReserveStatusEnum.Registered,
                    OwnerDecision = (int)ClinicReserveOwnerDecisionEnum.NotRequired,
                    CreateDate = now,
                    Items = set.Packages.Select(p => new ClinicReserveItem
                    {
                        ClinicServiceId = p.ClinicServiceId,
                        ClinicServicePackageId = p.Id,
                        PackagePrice = p.Price,
                        OnlineAmount = ClinicReserveRules.Deposit(p.Price, p.PrePaymentPrice),
                        DurationMinutes = ClinicReserveRules.EffectiveDuration(p.DurationMinutes),
                        PackageName = p.Name,
                        Status = (int)Application.Services.ClinicSrvs.ClinicReserveItemSrv.ClinicReserveItemStatusEnum.Pending,
                        CreateDate = now,
                    }).ToList(),
                };
                reserve.ReserveCode = PaymentCodeGenerator.Create(
                    PaymentCallbackTypeEnum.ClinicReserve, now, await _context.GetNextBusinessCodeNumberAsync());

                var promotion = await new VenueServiceDiscounts(_context).FindAutomaticAsync(
                    ClubRewardTargetTypeEnum.Clinic, reserve.ClinicId,
                    reserve.Items.Select(item => (item.ClinicServiceId, item.ClinicServicePackageId, item.OnlineAmount)));
                reserve.RebateId = promotion.Id;
                reserve.ServiceRebateQuoted = promotion.Id.HasValue;
                reserve.RebatePrice = promotion.Amount;
                reserve.PaymentPrice = ClinicReserveRules.PaymentAfterRebate(online, promotion.Amount);

                await _context.ClinicReserves.AddAsync(reserve);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return (await FindAsync(reserve.Id, bookerId, null));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Creating clinic reserve failed for clinic {ClinicId}, booker {BookerId}.", dto?.ClinicId, bookerId);
                return Fail(Resource.Notification.Unsuccess);
            }
        }


        public Task<BaseResultDto<ClinicReserveVDto>> RescheduleAsync(long id, DateTime newDoDate, long? ownerUserId) =>
            _reschedule.ProposeAsync(id, newDoDate, ownerUserId);

        public Task<BaseResultDto<ClinicReserveVDto>> DecideRescheduleAsync(long id, long proposalId, long bookerId, bool accept) =>
            _reschedule.DecideAsync(id, proposalId, bookerId, accept);

        private async Task<VenueRescheduleBooking> LoadRescheduleBookingAsync(long id)
        {
            var reserve = await _context.ClinicReserves.AsNoTracking().Include(r => r.Clinic).SingleOrDefaultAsync(r => r.Id == id);
            if (reserve == null)
                return null;
            Entities.Entities.Trip linkedTrip = null;
            DateTime tripDeparture = default;

            async Task<(string Error, long? SlotId)> CheckAsync(DateTime start)
            {
                var end = start.AddMinutes(reserve.DurationMinutes);
                linkedTrip = await LinkedPetResanTripHelper.FindForRescheduleAsync(_context, PaymentCallbackTypeEnum.ClinicReserve, id);
                var tripError = LinkedPetResanTripHelper.PlanReschedule(linkedTrip, start, end, out tripDeparture);
                if (tripError != null)
                    return (tripError, null);
                var slot = await CheckSlotAsync(reserve.ClinicId, start, end, reserve.AssigneeUserId, reserve.UserPetId,
                    includeHolds: true, excludeReserveId: reserve.Id, reserve.Clinic.MaxConcurrentPets);
                return (slot.Error, slot.ClinicTimeId);
            }

            async Task MoveAsync(DateTime start, long? slotId, DateTime now)
            {
                var end = start.AddMinutes(reserve.DurationMinutes);
                var deadline = ClinicReserveRules.IsPending(reserve.OwnerDecision) ? ClinicReserveRules.Deadline(now, start) : reserve.OwnerApprovalDeadline;
                await _context.ClinicReserves.Where(r => r.Id == id).ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.OriginalDoDate, r => r.OriginalDoDate ?? r.DoDate)
                    .SetProperty(r => r.DoDate, start)
                    .SetProperty(r => r.EndDate, end)
                    .SetProperty(r => r.ClinicTimeId, slotId)
                    .SetProperty(r => r.RescheduleCount, r => r.RescheduleCount + 1)
                    .SetProperty(r => r.LastRescheduleDate, now)
                    .SetProperty(r => r.OwnerApprovalDeadline, deadline));
                LinkedPetResanTripHelper.ApplyReschedule(linkedTrip, tripDeparture);
                await ClinicReserveReminders.ShiftAsync(_context, id, start);
            }

            async Task NotifyMovedAsync()
            {
                await _notifier.ReserveRescheduledAsync(id, byOwner: true, reserve.DoDate);
                if (linkedTrip != null)
                    await _notifier.TripRescheduledForDriverAsync(id, linkedTrip.Id);
            }

            return new VenueRescheduleBooking(reserve.BookerId, reserve.DoDate,
                reserve.IsReserved && !reserve.IsCancel && reserve.DoneDate == null && reserve.Status != (int)ClinicReserveStatusEnum.Complete,
                actor => Task.FromResult(reserve.Clinic.OwnerId == actor), CheckAsync, MoveAsync, NotifyMovedAsync);
        }

        private IQueryable<ClinicReserve> FilterReserves(ClinicReserveSearchInputDto input)
        {
            var query = _context.ClinicReserves.AsNoTracking().AsQueryable();
            if (input.BookerId.HasValue)
                query = query.Where(r => r.BookerId == input.BookerId.Value);
            if (input.ClinicId.HasValue)
                query = query.Where(r => r.ClinicId == input.ClinicId.Value);
            if (input.ProviderId.HasValue)
                query = query.Where(r => r.Clinic.ProviderId == input.ProviderId.Value);
            if (input.OwnerUserId.HasValue)
                query = query.Where(r => r.Clinic.OwnerId == input.OwnerUserId.Value);
            if (input.AssigneeUserId.HasValue)
            {
                var assignee = input.AssigneeUserId.Value;
                query = query.Where(r => r.AssigneeUserId == assignee &&
                    (r.Clinic.OwnerId == assignee || r.Clinic.ClinicUsers.Any(u => u.UserId == assignee && !u.Deleted && u.Active && u.UserAccept == true)));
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
                                         r.Booker.Mobile.Contains(q) || r.Clinic.Name.Contains(q));
            }

            return query;
        }

        public ClinicReservePage Search(ClinicReserveSearchInputDto input)
        {
            var query = FilterReserves(input);
            var total = query.TagWith("Pastil.ClinicReserve.Search.Count").Count();
            var oldestFirst = input.SortBy == SortEnum.Old;
            var ordered = oldestFirst ? query.OrderBy(r => r.Id) : query.OrderByDescending(r => r.Id);
            var skip = (input.PageIndex - 1) * input.PageSize;
            var pageIds = ordered.Skip(skip).Take(input.PageSize).Select(r => r.Id);
            var page = _context.ClinicReserves.AsNoTracking().Where(r => pageIds.Contains(r.Id));
            var rows = skip < total
                ? Project(page).TagWith("Pastil.ClinicReserve.Search.Page").ToList()
                : new List<ClinicReserveVDto>();
            rows.Sort((left, right) => oldestFirst ? left.Id.CompareTo(right.Id) : right.Id.CompareTo(left.Id));
            LoadItemsAsync(rows).GetAwaiter().GetResult();
            var now = DateTime.Now;
            foreach (var row in rows)
                Finish(row, now);
            var hideTripAmounts = input.OwnerUserId.HasValue || input.ProviderId.HasValue || input.AssigneeUserId.HasValue;
            var linkedTrips = Application.Services.TripSrv.TripSrv.LinkedPetResanTripHelper
                .ForClinicReservesAsync(_context, rows.Select(r => r.Id)).GetAwaiter().GetResult();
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
            return new ClinicReservePage { PageIndex = input.PageIndex, PageSize = input.PageSize, TotalCount = total, List = rows };
        }

        public Task<VenueReservationListPage> SearchUnifiedAsync(ClinicReserveSearchInputDto input, bool includeOnline, CancellationToken ct)
        {
            var rows = FilterReserves(input).Select(r => new VenueReservationListItem
            {
                Id = r.Id,
                IsOnline = false,
                ReserveCode = r.ReserveCode,
                VenueName = r.Clinic.Name,
                ServiceName = r.ClinicService.Assistance.Name,
                BookerName = ((r.Booker.FirstName ?? "") + " " + (r.Booker.LastName ?? "")).Trim(),
                BookerMobile = r.Booker.Mobile,
                PetName = r.UserPet.Name,
                CreateDate = r.CreateDate,
                DoDate = r.DoDate,
                PaymentPrice = r.PaymentPrice,
                Status = r.Status,
                OnlineStatus = (int?)null,
                NeedsAdminAction = false,
                OwnerDecision = r.OwnerDecision,
                IsReserved = r.IsReserved,
                IsCancel = r.IsCancel,
                CancelledByBooker = r.CancelledByBooker,
            });
            if (input.NeedsAdminAction == true)
                rows = rows.Where(_ => false);
            if (includeOnline)
                rows = rows.Concat(VenueReservationList.OnlineRows(_context, SettlementKindEnum.Clinic, input.ClinicId,
                    input.ProviderId, input.BookerId, input.UserPetId, input.AssigneeUserId, input.Unassigned,
                    input.Status, input.OwnerDecision, input.OnlyPaid, input.IsCancel, input.DateFrom, input.DateTo, input.Q, input.NeedsAdminAction));
            return VenueReservationList.PageAsync(rows, input, ct);
        }

        public async Task<BaseResultDto<ClinicReserveVDto>> FindAsync(long id, long? bookerId, long? ownerUserId)
        {
            var query = _context.ClinicReserves.AsNoTracking().Where(r => r.Id == id);
            if (bookerId.HasValue)
                query = query.Where(r => r.BookerId == bookerId.Value);
            if (ownerUserId.HasValue)
                query = query.Where(r => r.Clinic.OwnerId == ownerUserId.Value);
            var item = await Project(query).FirstOrDefaultAsync();
            if (item == null)
                return Fail(Resource.Notification.NothingFound);
            await LoadItemsAsync([item]);
            Finish(item, DateTime.Now);
            item.PendingReschedule = await _reschedule.PendingAsync(id, item.DoDate,
                item.IsReserved && !item.IsCancel && item.DoneDate == null && item.Status != (int)ClinicReserveStatusEnum.Complete);
            var trips = await Application.Services.TripSrv.TripSrv.LinkedPetResanTripHelper.ForClinicReservesAsync(_context, new[] { item.Id });
            item.PetResanTrip = trips.TryGetValue(item.Id, out var linkedTrip) ? linkedTrip : null;
            item.TotalPrice = item.PaymentPrice + (item.PetResanTrip?.Payable() ?? 0);
            if (ownerUserId.HasValue)
            {
                item.PetResanTrip?.HideAmounts();
                item.TotalPrice = item.PaymentPrice;
            }
            if (bookerId.HasValue)
            {
                item.HideCommission = true;
                item.ProviderShare = 0;
                item.SiteShare = 0;
                item.CommissionPercent = 0;
                item.Permitted = false;
            }
            return new BaseResultDto<ClinicReserveVDto>(true, item);
        }

        public async Task<BaseResultDto<ClinicReserveVDto>> FindForAssigneeAsync(long id, long userId)
        {
            var allowed = await _context.ClinicReserves.AsNoTracking().AnyAsync(r =>
                r.Id == id && r.IsReserved && r.AssigneeUserId == userId &&
                (r.Clinic.OwnerId == userId || r.Clinic.ClinicUsers.Any(u => u.UserId == userId && !u.Deleted && u.Active && u.UserAccept == true)));
            if (!allowed)
                return Fail(Resource.Notification.NothingFound);
            var result = await FindAsync(id, null, null);
            if (result.IsSuccess && result.Data != null)
            {
                result.Data.HideCommission = true;
                result.Data.ProviderShare = 0;
                result.Data.SiteShare = 0;
                result.Data.CommissionPercent = 0;
                result.Data.PetResanTrip?.HideAmounts();
                result.Data.TotalPrice = result.Data.PaymentPrice;
            }
            return result;
        }

        public async Task<BaseResultDto<ClinicReserveVDto>> AssignAsync(long id, long? assigneeUserId, long? ownerUserId)
        {
            try
            {
                await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
                var reserve = await _context.ClinicReserves.AsTracking()
                    .Include(r => r.Clinic)
                    .FirstOrDefaultAsync(r => r.Id == id);
                if (reserve == null)
                {
                    await transaction.RollbackAsync();
                    return Fail(Resource.Notification.NothingFound);
                }
                if (ownerUserId.HasValue && reserve.Clinic.OwnerId != ownerUserId.Value)
                {
                    await transaction.RollbackAsync();
                    return Fail(Resource.Notification.AccessDenied);
                }
                if (!reserve.IsReserved || reserve.IsCancel || reserve.Status == (int)ClinicReserveStatusEnum.Complete)
                {
                    await transaction.RollbackAsync();
                    return Fail(Resource.Notification.VenueReserveAssignNotAllowed);
                }
                if (reserve.AssigneeUserId == assigneeUserId)
                {
                    await transaction.RollbackAsync();
                    return await FindAsync(reserve.Id, null, ownerUserId);
                }

                var error = await ValidateAssigneeAsync(assigneeUserId, reserve.ClinicServiceId, reserve.ClinicId);
                if (error != null)
                {
                    await transaction.RollbackAsync();
                    return Fail(error);
                }
                if (assigneeUserId.HasValue)
                {
                    var busy = await _context.ClinicReserves.AsNoTracking().AnyAsync(r =>
                        r.Id != reserve.Id && r.AssigneeUserId == assigneeUserId && r.IsReserved && !r.IsCancel &&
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

                if (assigneeUserId.HasValue && assigneeUserId.Value != reserve.Clinic.OwnerId)
                    await _notifier.ReserveAssignedAsync(reserve.Id);
                return await FindAsync(reserve.Id, null, ownerUserId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Assigning clinic reserve {ReserveId} failed.", id);
                return Fail(Resource.Notification.Unsuccess);
            }
        }


        public async Task<BaseResultDto> SetRebateCodeAsync(long id, string rebateCode, long bookerId)
        {
            if (string.IsNullOrWhiteSpace(rebateCode))
                return new BaseResultDto(false, Resource.Notification.Unsuccess);
            await using var transaction = _context.CurrentTransaction == null
                ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null;
            await _context.AcquireTransactionLockAsync($"reserve-edit:clinic:{id}");
            var reserve = await _context.ClinicReserves.AsTracking()
                .Include(r => r.ClinicService)
                .FirstOrDefaultAsync(r => r.Id == id && r.BookerId == bookerId && !r.IsReserved && !r.IsCancel);
            if (reserve == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var locked = await GuardFinancialChangeAsync(reserve.Id);
            if (locked != null)
                return locked;

            var rebate = _rebateService.GetRebateByCodeAsync(reserve, reserve.ClinicService.AssistanceId, rebateCode.Trim());
            if (!rebate.IsSuccess)
                return new BaseResultDto(false, rebate.Messages);

            if (rebate.Data.TargetType == ClubRewardTargetTypeEnum.Clinic && rebate.Data.TargetId == reserve.ClinicId)
            {
                var grossSite = await GrossSiteShareAsync(reserve);
                if (!VenueFundedRebateRules.CanFund(reserve.OnlineAmount, Math.Min(rebate.Data.FinalPrice, reserve.OnlineAmount), grossSite, rebate.Data.SiteFundedPercent ?? 0m))
                    return new BaseResultDto(false, Resource.Notification.NotPossibleUseRebateCode);
            }

            reserve.RebateId = rebate.Data.Id;
            reserve.ServiceRebateQuoted = VenueServiceDiscounts.IsScoped(rebate.Data.ScopeType);
            reserve.RebatePrice = Math.Min(rebate.Data.FinalPrice, reserve.OnlineAmount);
            reserve.PaymentPrice = ClinicReserveRules.PaymentAfterRebate(reserve.OnlineAmount, reserve.RebatePrice);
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
            await _context.AcquireTransactionLockAsync($"reserve-edit:clinic:{id}");
            var reserve = await _context.ClinicReserves.AsTracking()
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
            await _context.AcquireTransactionLockAsync($"reserve-edit:clinic:{id}");
            var reserve = await _context.ClinicReserves.AsTracking()
                .FirstOrDefaultAsync(r => r.Id == id && r.BookerId == bookerId);
            if (reserve == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (reserve.IsCancel)
                return new BaseResultDto(false, Resource.Notification.ClinicReserveCannotCancel);
            if (reserve.IsReserved || reserve.Status != (int)ClinicReserveStatusEnum.Registered)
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
                _context, PaymentCallbackTypeEnum.ClinicReserve.ToString(), reserveId.ToString(),
                Resource.Notification.PaymentReserveAlreadyPaid);


        public async Task<BaseResultDto> ClinicReservePaymentCallback(long? reserveId, bool fromWallet = false)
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
                var reserve = await _context.ClinicReserves
                    .Include(r => r.Clinic).Include(r => r.ClinicService).Include(r => r.Rebate)
                    .AsTracking().FirstOrDefaultAsync(r => r.Id == reserveId);
                if (reserve == null)
                    return new BaseResultDto(false, Resource.Notification.NothingFound);
                if (reserve.IsReserved)
                    return new BaseResultDto(true);
                if (reserve.IsCancel)
                    return new BaseResultDto(false, Resource.Notification.ClinicReserveCannotCancel);

                var now = DateTime.Now;
                if (reserve.DoDate <= now)
                    return new BaseResultDto(false, Resource.Notification.ClinicReserveDatePassed);
                if (!reserve.Clinic.Active || !reserve.Clinic.Approved || reserve.Clinic.Deleted)
                    return new BaseResultDto(false, Resource.Notification.ClinicReserveClinicUnavailable);

                var slot = await CheckSlotAsync(reserve.ClinicId, reserve.DoDate, reserve.EndDate, reserve.AssigneeUserId, reserve.UserPetId,
                    includeHolds: false, excludeReserveId: reserve.Id, reserve.Clinic.MaxConcurrentPets);
                if (slot.Error != null)
                    return new BaseResultDto(false, slot.Error);

                await ApplyCommissionAsync(reserve);
                var loyalty = Application.Services.PastilClubSrvs.LoyaltySrv.ClubPaymentAmounts.Venue(
                    reserve.Rebate, reserve.OnlineAmount, reserve.CommissionPercent, reserve.SiteShare, reserve.RebatePrice, reserve.ServiceRebateQuoted);
                await _clubPoints.CapturePaymentAsync(reserve.BookerId, ClubPointSourceTypeEnum.ClinicReservation, reserve.Id.ToString(),
                    reserve.OnlineAmount, loyalty.Commission, loyalty.PastilDiscount, reserve.PaymentPrice);

                if (!fromWallet)
                {
                    reserve.FromWallet = false;
                    reserve.WalletPrice = 0;
                }

                if (fromWallet && reserve.FromWallet && reserve.WalletPrice > 0)
                {
                    var wallet = await _walletService.InsertUpdateClinicReserveAsync(new WalletDto
                    {
                        Painding = false,
                        Amount = reserve.WalletPrice,
                        UserId = reserve.BookerId,
                        ClinicReserveId = reserve.Id,
                    }, true);
                    if (!wallet.IsSuccess)
                        return new BaseResultDto(false);
                }
                if (reserve.Rebate != null)
                    _rebateService.IncreaseUseCount(reserve);

                reserve.IsReserved = true;
                reserve.Status = (int)ClinicReserveStatusEnum.Paid;
                reserve.PaidDate = now;
                reserve.OwnerDecision = (int)ClinicReserveOwnerDecisionEnum.Pending;
                reserve.OwnerDecisionDate = null;
                reserve.OwnerDecisionReason = null;
                reserve.OwnerApprovalDeadline = ClinicReserveRules.Deadline(now, reserve.DoDate);


                var earnedScore = Math.Floor(reserve.PaymentPrice / 10000);
                if (earnedScore > 0)
                {
                    try
                    {
                        await _scoreService.AddScoreAsync(reserve.BookerId, earnedScore, ScoreTransactionType.ScoreTransactionType_ClinicReserve, reserve.Id.ToString());
                    }
                    catch (Exception scoreEx)
                    {
                        _logger.LogError(scoreEx, "Adding score for clinic reserve {ReserveId} failed.", reserve.Id);
                    }
                }
                await _context.SaveChangesAsync();

                await _notifier.ReservePaidAsync(reserve.Id);
                return new BaseResultDto(true, Resource.Notification.Success);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Clinic reserve payment callback failed for reserve {ReserveId}.", reserveId);
                return new BaseResultDto(false);
            }
        }


        public async Task<BaseResultDto<ClinicReserveVDto>> CompleteAsync(long id, long? userId, ReserveCompleteDto dto = null)
        {
            await using var completionTransaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await _context.AcquireTransactionLockAsync($"reserve-edit:clinic:{id}");
            var reserve = await _context.ClinicReserves.AsNoTracking()
                .Where(r => r.Id == id)
                .Select(r => new { r.Status, r.IsReserved, r.IsCancel, r.OwnerDecision, r.DoDate, r.Price, r.OnlineAmount, r.PaymentPrice, r.SiteShare, r.CommissionPercent, r.BookerId, r.AssigneeUserId, r.Clinic.OwnerId })
                .FirstOrDefaultAsync();
            if (reserve == null)
                return Fail(Resource.Notification.NothingFound);
            if (!ReserveCompleteRules.CanComplete(userId, reserve.OwnerId, reserve.AssigneeUserId))
                return Fail(Resource.Notification.AccessDenied);
            if (reserve.Status == (int)ClinicReserveStatusEnum.Complete)
                return Fail(Resource.Notification.ClinicReserveAlreadyCompleted);
            if (!reserve.IsReserved || reserve.IsCancel)
                return Fail(Resource.Notification.ClinicReserveNotPaid);
            if (!ClinicReserveRules.CanComplete(reserve.OwnerDecision))
                return Fail(Resource.Notification.ClinicReserveAwaitingOwnerApproval);
            if (userId.HasValue && !(await ReserveInvoiceAccess.CheckAsync(_context, "clinic", id, userId.Value, false, default)).CanRead)
                return Fail(Resource.Notification.AccessDenied);
            if (reserve.DoDate > DateTime.Now)
                return Fail(Resource.Notification.ClinicReserveNotStartedYet);

            if (dto?.PackageChanges?.HasChanges == true)
            {
                if (_completionPackages == null)
                    return Fail(Resource.Notification.InvalidData);
                var packageError = await _completionPackages.ApplyAsync("clinic", id, dto.PackageChanges, userId ?? 0, !userId.HasValue);
                if (packageError != null) return Fail(packageError);
            }
            var amounts = await _context.ClinicReserves.AsNoTracking().Where(r => r.Id == id)
                .Select(r => new { r.Price, r.OnlineAmount, r.PaymentPrice, r.SiteShare, r.CommissionPercent }).FirstAsync();

            dto ??= new ReserveCompleteDto();
            var invoiceError = await ReserveVenueCompletionFinancials.PrepareAsync(_context, "clinic", id, amounts.Price, amounts.OnlineAmount, dto);
            if (invoiceError != null) return Fail(invoiceError);

            if (await new Application.Services.ReservationTransferSrv.TransferSettlementService(_context).HasOutstandingAsync("clinic", id))
                return Fail(Application.Services.ReservationTransferSrv.TransferSettlementService.CollectBeforeCompletion);
            var result = ReserveCompleteRules.Evaluate(amounts.Price, amounts.OnlineAmount, dto, reserve.Price, allowFinalBelowOnlineAmount: true);
            if (result.Error != null)
                return Fail(result.Error);
            var (providerShare, siteShare, finalCommissionPercent) = await ReserveFinalCommission.CalculateAsync(
                _context, "clinic", id, result.FinalAmount, amounts.PaymentPrice,
                amounts.SiteShare, amounts.CommissionPercent);

            var now = DateTime.Now;
            var completeStatus = (int)ClinicReserveStatusEnum.Complete;
            var updated = await _context.ClinicReserves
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
                return Fail(Resource.Notification.ClinicReserveAlreadyCompleted);

            await new Application.Services.ReservationReviewSrv.CustomerBookingReviews(_context).QueueAsync("clinic", id);
            await completionTransaction.CommitAsync();
            await completionTransaction.DisposeAsync();

            await SafeAsync(() => _clubPoints.ClinicReserveCompletedAsync(reserve.BookerId, id), id, "club points");
            if (result.NotReceived && _debtService != null)
                await SafeAsync(() => _debtService.CollectForUserAsync(reserve.BookerId), id, "unpaid debt auto collect");

            var item = await Project(_context.ClinicReserves.AsNoTracking().Where(r => r.Id == id)).FirstOrDefaultAsync();
            if (item != null)
            {
                await LoadItemsAsync([item]);
                Finish(item, DateTime.Now);
                if (userId.HasValue && userId.Value != reserve.OwnerId)
                {
                    item.HideCommission = true;
                    item.ProviderShare = 0;
                    item.SiteShare = 0;
                    item.CommissionPercent = 0;
                }
            }
            return new BaseResultDto<ClinicReserveVDto>(true, Resource.Notification.Success, item);
        }


        private sealed record PackageSet(List<PackageInfo> Packages, PackageInfo Primary, int DurationMinutes);

        /// <summary>
        /// بسته‌ی اصلی + بسته‌های اضافه‌ی یک رزرو: همه رزروشدنی، از یک کلینیک، شناسه‌ی هر بسته یکتا؛ مدت نوبت = بیشترین مدت بین بسته‌ها (جمع نمی‌شود) و از سقف یک روز کمتر.
        /// expectedClinicId پر باشد باید با کلینیکِ همه‌ی بسته‌ها یکی باشد.
        /// </summary>
        private async Task<(PackageSet Set, string Error)> BuildSetAsync(IReadOnlyList<long> packageIds, long? expectedClinicId, int? mode)
        {
            var requested = (packageIds ?? Array.Empty<long>()).Where(id => id > 0).ToList();
            var ids = requested.Distinct().ToList();
            if (ids.Count != requested.Count)
                return (null, Resource.Notification.ClinicReserveDuplicateService);
            if (ids.Count == 0)
                return (null, Resource.Notification.ClinicReservePackageInvalid);
            var packages = new List<PackageInfo>();
            foreach (var id in ids)
            {
                var package = await LoadBookablePackageAsync(id, mode);
                if (package == null || (expectedClinicId.HasValue && package.ClinicId != expectedClinicId.Value))
                    return (null, Resource.Notification.ClinicReservePackageInvalid);
                if (mode.HasValue && !package.OfferedInMode)
                    return (null, Resource.Notification.ClinicReservePackageNotOffered);
                packages.Add(package);
            }
            if (packages.Select(p => p.ClinicId).Distinct().Count() > 1)
                return (null, Resource.Notification.ClinicReservePackageInvalid);
            var duration = packages.Max(p => ClinicReserveRules.EffectiveDuration(p.DurationMinutes));
            if (duration > ClinicReserveRules.MaxTotalMinutes)
                return (null, Resource.Notification.ClinicReserveTooLong);
            return (new PackageSet(packages, packages[0], duration), null);
        }

        /// <summary>
        /// سهم هر بسته: مبلغ پرداخت‌شده بین بسته‌ها (و هزینه‌ی دریافت/تحویل) به نسبت سهمشان از مبلغ آنلاین تقسیم می‌شود و کمیسیون هر بخش
        /// با درصد خودش (خدمت، یا پیش‌فرض کلینیک) حساب می‌شود؛ مجموع سهم‌ها همیشه دقیقاً برابر مبلغ پرداخت است.
        /// </summary>
        private async Task ApplyCommissionAsync(ClinicReserve reserve)
        {
            var items = await _context.ClinicReserveItems.AsTracking()
                .Where(i => i.ClinicReserveId == reserve.Id && i.Status != (int)Application.Services.ClinicSrvs.ClinicReserveItemSrv.ClinicReserveItemStatusEnum.Cancelled).OrderBy(i => i.Id).ToListAsync();
            if (reserve.ServiceRebateQuoted && VenueFundedRebateRules.IsFundedBy(reserve.Rebate, ClubRewardTargetTypeEnum.Clinic, reserve.ClinicId) &&
                VenueServiceDiscounts.IsScoped(reserve.Rebate))
            {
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

            var clinicPercent = reserve.Clinic.CommissionPercent;
            var servicePercents = await _context.ClinicServices.AsNoTracking()
                .Where(s => items.Select(i => i.ClinicServiceId).Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.CommissionPercent);
            var funded = VenueFundedRebateRules.IsFundedBy(reserve.Rebate, ClubRewardTargetTypeEnum.Clinic, reserve.ClinicId);

            if (items.Count == 0)
            {
                reserve.CommissionPercent = ClinicReserveRules.ResolveCommission(reserve.ClinicService.CommissionPercent, clinicPercent);
                if (funded)
                {
                    var grossSite = ClinicReserveRules.Split(reserve.OnlineAmount, reserve.CommissionPercent).Site;
                    (reserve.ProviderShare, reserve.SiteShare) = VenueFundedRebateRules.Split(reserve.OnlineAmount, reserve.RebatePrice, grossSite, VenueFundedRebateRules.SitePercent(reserve.Rebate));
                }
                else
                    (reserve.ProviderShare, reserve.SiteShare) = ClinicReserveRules.Split(reserve.PaymentPrice, reserve.CommissionPercent);
                return;
            }

            var parts = items.Select(i => (Weight: i.OnlineAmount, Percent: ClinicReserveRules.ResolveCommission(servicePercents.GetValueOrDefault(i.ClinicServiceId), clinicPercent))).ToList();

            var shares = funded
                ? VenueFundedRebateRules.Allocate(ClinicReserveRules.AllocateCommission(reserve.OnlineAmount, parts), reserve.RebatePrice, VenueFundedRebateRules.SitePercent(reserve.Rebate))
                : ClinicReserveRules.AllocateCommission(reserve.PaymentPrice, parts);
            for (var index = 0; index < items.Count; index++)
            {
                items[index].CommissionPercent = parts[index].Percent;
                items[index].ProviderShare = shares[index].Provider;
                items[index].SiteShare = shares[index].Site;
            }
            reserve.ProviderShare = shares.Sum(s => s.Provider);
            reserve.SiteShare = shares.Sum(s => s.Site);
            reserve.CommissionPercent = reserve.PaymentPrice > 0
                ? Math.Round((decimal)reserve.SiteShare * 100m / (decimal)reserve.PaymentPrice, 2)
                : parts[0].Percent;
        }

        private async Task<double> GrossSiteShareAsync(ClinicReserve reserve)
        {
            var items = await _context.ClinicReserveItems.AsNoTracking()
                .Where(item => item.ClinicReserveId == reserve.Id && item.Status != (int)Application.Services.ClinicSrvs.ClinicReserveItemSrv.ClinicReserveItemStatusEnum.Cancelled).OrderBy(item => item.Id).ToListAsync();
            var clinicPercent = await _context.Clinics.AsNoTracking()
                .Where(clinic => clinic.Id == reserve.ClinicId).Select(clinic => clinic.CommissionPercent).FirstAsync();
            if (items.Count == 0)
                return ClinicReserveRules.Split(reserve.OnlineAmount,
                    ClinicReserveRules.ResolveCommission(reserve.ClinicService.CommissionPercent, clinicPercent)).Site;
            var servicePercents = await _context.ClinicServices.AsNoTracking()
                .Where(service => items.Select(item => item.ClinicServiceId).Contains(service.Id))
                .ToDictionaryAsync(service => service.Id, service => service.CommissionPercent);
            var parts = items.Select(item => (Weight: item.OnlineAmount,
                Percent: ClinicReserveRules.ResolveCommission(servicePercents.GetValueOrDefault(item.ClinicServiceId), clinicPercent))).ToList();
            return ClinicReserveRules.AllocateCommission(reserve.OnlineAmount, parts).Sum(share => share.Site);
        }

        /// <summary>Price/PrePaymentPrice همان قیمتِ نحوه‌ی ارائه‌ی انتخاب‌شده است (بدون mode = قیمت پایه). OfferedInMode = false یعنی بسته در این حالت ارائه نمی‌شود.</summary>
        private sealed record PackageInfo(
            long Id, long ClinicServiceId, long ClinicId, double Price, double PrePaymentPrice, string PetSize,
            int DurationMinutes, bool ServiceAtHome, bool ServiceInPerson, bool ServiceOnline,
            int MaxConcurrentPets, long AssistanceId, long CityId, bool OfferedInMode, string Name);

        private async Task<PackageInfo> LoadBookablePackageAsync(long packageId, int? mode)
        {
            var row = await _context.ClinicServicePackages.AsNoTracking()
                .Where(p => p.Id == packageId && !p.Deleted && p.Active
                            && !p.ClinicService.Deleted && p.ClinicService.Active && p.ClinicService.Approved
                            && !p.ClinicService.Clinic.Deleted && p.ClinicService.Clinic.Active && p.ClinicService.Clinic.Approved)
                .Select(p => new
                {
                    p.Id, p.Name, p.ClinicServiceId, ClinicId = p.ClinicService.ClinicId, p.Price, p.PrePaymentPrice, p.PetSize,
                    p.ClinicService.DurationMinutes, p.ClinicService.Clinic.ServiceAtHome, p.ClinicService.Clinic.ServiceInPerson,
                    p.ClinicService.Clinic.ServiceOnline, p.ClinicService.Clinic.MaxConcurrentPets,
                    p.ClinicService.AssistanceId, p.ClinicService.Clinic.CityId,
                    Types = p.Types.Where(x => !x.Deleted).Select(x => new { x.Mode, x.Price, x.PrePaymentPrice }).ToList(),
                })
                .FirstOrDefaultAsync();
            if (row == null)
                return null;

            var price = row.Price;
            var pre = row.PrePaymentPrice;
            var offered = true;
            if (mode.HasValue)
            {
                var types = row.Types.Select(x => (x.Mode, x.Price, x.PrePaymentPrice)).ToList();
                var resolved = ClinicReserveRules.ResolveModePrice(row.Price, row.PrePaymentPrice, types, mode.Value);
                offered = resolved.HasValue;
                if (resolved.HasValue)
                    (price, pre) = resolved.Value;
            }
            return new PackageInfo(
                row.Id, row.ClinicServiceId, row.ClinicId, price, pre, row.PetSize, row.DurationMinutes,
                row.ServiceAtHome, row.ServiceInPerson, row.ServiceOnline, row.MaxConcurrentPets, row.AssistanceId, row.CityId, offered, row.Name);
        }

        /// <summary>نحوه‌ی ارائه باید یکی از سه حالت باشد و کلینیک آن را ارائه دهد. null = معتبر.</summary>
        private static string ValidateOffered(PackageInfo package, int mode)
        {
            if (!Enum.IsDefined(typeof(ClinicServiceModeEnum), mode))
                return Resource.Notification.ClinicReserveModeInvalid;
            return (ClinicServiceModeEnum)mode switch
            {
                ClinicServiceModeEnum.Online => package.ServiceOnline ? null : Resource.Notification.ClinicReserveOnlineUnavailable,
                ClinicServiceModeEnum.InPerson => package.ServiceInPerson ? null : Resource.Notification.ClinicReserveSalonServiceUnavailable,
                _ => package.ServiceAtHome ? null : Resource.Notification.ClinicReserveHomeServiceUnavailable,
            };
        }

        /// <summary>null = معتبر.</summary>
        private async Task<string> ValidateModeAsync(ClinicReserveInputDto dto, PackageInfo package, long bookerId)
        {
            var offered = ValidateOffered(package, dto.Mode);
            if (offered != null)
                return offered;
            if (dto.Mode == (int)ClinicServiceModeEnum.InPlace)
            {
                if (!dto.AddressId.HasValue)
                    return Resource.Notification.ClinicReserveAddressRequired;
                var address = await _context.Addresses.AsNoTracking()
                    .Where(a => a.Id == dto.AddressId.Value && a.UserId == bookerId && !a.Deleted)
                    .Select(a => new { a.CityId }).FirstOrDefaultAsync();
                if (address == null)
                    return Resource.Notification.ClinicReserveAddressRequired;
                var zones = await _context.ClinicZones.AsNoTracking()
                    .Where(z => z.ClinicId == package.ClinicId && !z.Deleted).Select(z => z.CityId).ToListAsync();
                var inZone = zones.Count > 0 ? zones.Contains(address.CityId) : address.CityId == package.CityId;
                return inZone ? null : Resource.Notification.ClinicReserveAddressOutOfZone;
            }
            return null;
        }

        private Task<string> ValidateAssigneeAsync(long? assigneeUserId, PackageInfo package) =>
            ValidateAssigneeAsync(assigneeUserId, package.ClinicServiceId, package.ClinicId);

        private async Task<string> ValidateAssigneeAsync(long? assigneeUserId, long clinicServiceId, long clinicId)
        {
            if (!assigneeUserId.HasValue)
                return null;
            var serviceUsers = await _context.ClinicServiceUsers.AsNoTracking()
                .Where(u => u.ClinicServiceId == clinicServiceId && !u.Deleted && u.Active).Select(u => u.UserId).ToListAsync();
            if (serviceUsers.Count > 0)
                return serviceUsers.Contains(assigneeUserId.Value) ? null : Resource.Notification.ClinicReserveAssigneeInvalid;

            var allowed = await _context.ClinicUsers.AsNoTracking()
                .Where(u => u.ClinicId == clinicId && !u.Deleted && u.Active && u.UserAccept == true).Select(u => u.UserId).ToListAsync();
            allowed.Add(await _context.Clinics.AsNoTracking().Where(g => g.Id == clinicId).Select(g => g.OwnerId).FirstAsync());
            return allowed.Contains(assigneeUserId.Value) ? null : Resource.Notification.ClinicReserveAssigneeInvalid;
        }

        private sealed record SlotCheck(string Error, long? ClinicTimeId, int? Available = null);

        /// <summary>
        /// ساعت کاری، ظرفیت هم‌زمان، تداخل گرومر انتخابی و تداخل خودِ پت را بررسی می‌کند.
        /// includeHolds = رزروهای پرداخت‌نشده‌ی تازه هم ظرفیت را نگه می‌دارند (فقط هنگام ساخت).
        /// </summary>
        private async Task<SlotCheck> CheckSlotAsync(
            long clinicId, DateTime start, DateTime end, long? assigneeUserId, long userPetId,
            bool includeHolds, long? excludeReserveId, int clinicMaxConcurrent, bool ignoreWorkingHours = false)
        {
            var weekDay = ClinicReserveRules.WeekDayNumber(start);
            var rows = await _context.ClinicTimes.AsNoTracking()
                .Where(t => t.ClinicId == clinicId && !t.Deleted && t.Active && t.WeekDay.Number == weekDay)
                .Select(t => new { t.Id, t.StartTime, t.EndTime, t.Capacity }).ToListAsync();

            var from = start.TimeOfDay;
            var to = end.TimeOfDay;
            var row = rows.FirstOrDefault(r =>
                ClinicReserveRules.TryParseTime(r.StartTime, out var s) && ClinicReserveRules.TryParseTime(r.EndTime, out var e) &&
                from >= s && to <= e && end.Date == start.Date);
            if (row == null && !ignoreWorkingHours)
                return new SlotCheck(Resource.Notification.ClinicReserveOutsideWorkingHours, null);

            var now = DateTime.Now;
            var holdFrom = now - ClinicReserveRules.UnpaidHold;
            var overlapping = await _context.ClinicReserves.AsNoTracking()
                .Where(r => r.ClinicId == clinicId && !r.IsCancel && r.DoDate < end && r.EndDate > start
                            && (excludeReserveId == null || r.Id != excludeReserveId)
                            && (r.IsReserved || (includeHolds && r.CreateDate > holdFrom)))
                .Select(r => new { r.DoDate, r.EndDate, r.AssigneeUserId })
                .ToListAsync();

            var capacity = ClinicReserveRules.EffectiveCapacity(row?.Capacity ?? int.MaxValue, clinicMaxConcurrent);
            var concurrent = ClinicReserveRules.MaxConcurrency(overlapping.Select(r => (r.DoDate, r.EndDate)), start, end);
            if (concurrent >= capacity)
                return new SlotCheck(Resource.Notification.ClinicReserveSlotFull, null);
            if (assigneeUserId.HasValue && overlapping.Any(r => r.AssigneeUserId == assigneeUserId))
                return new SlotCheck(Resource.Notification.ClinicReserveSlotFull, null);

            var petBusy = await _context.ClinicReserves.AsNoTracking().AnyAsync(r =>
                r.UserPetId == userPetId && r.IsReserved && !r.IsCancel && r.DoDate < end && r.EndDate > start &&
                (excludeReserveId == null || r.Id != excludeReserveId));
            if (petBusy)
                return new SlotCheck(Resource.Notification.ClinicReservePetBusy, null);

            return new SlotCheck(null, row?.Id, capacity == int.MaxValue ? null : capacity - concurrent);
        }

        private IQueryable<ClinicReserveVDto> Project(IQueryable<ClinicReserve> query) =>
            query.Select(r => new ClinicReserveVDto
            {
                Id = r.Id,
                ReserveCode = r.ReserveCode,
                ClinicId = r.ClinicId,
                ClinicName = r.Clinic.Name,
                ClinicPhone = r.Clinic.Phone,
                ClinicAddress = r.Clinic.AddressValue,
                ClinicServiceId = r.ClinicServiceId,
                ServiceName = r.ClinicService.Assistance.Name,
                ClinicServicePackageId = r.ClinicServicePackageId,
                PackageName = r.ClinicServicePackage.Name,
                PackagePetSize = VenuePetSizes.ForRead(r.ClinicServicePackage.PetSize),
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
                Mode = r.Mode,
                AddressId = r.AddressId,
                AddressValue = r.Address == null ? null : r.Address.AddressValue,
                BookerNote = r.BookerNote,
                PackagePrice = r.PackagePrice,
                Price = r.Price,
                OnlineAmount = r.OnlineAmount,
                PayAtVenue = (r.FinalAmount ?? r.Price) > r.OnlineAmount ? (r.FinalAmount ?? r.Price) - r.OnlineAmount : 0,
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
                CallStartDate = r.CallStartDate,
                CallEndDate = r.CallEndDate,
            });

        private async Task LoadItemsAsync(IReadOnlyCollection<ClinicReserveVDto> reserves)
        {
            if (reserves.Count == 0)
                return;

            var ids = reserves.Select(r => r.Id).ToArray();
            var items = await _context.ClinicReserveItems.AsNoTracking()
                .Where(i => ids.Contains(i.ClinicReserveId))
                .Select(i => new
                {
                    i.ClinicReserveId,
                    Item = new ClinicReserveItemVDto
                    {
                        Id = i.Id,
                        ClinicServiceId = i.ClinicServiceId,
                        ServiceName = i.ClinicService.Assistance.Name,
                        ClinicServicePackageId = i.ClinicServicePackageId,
                        PackageName = i.ClinicServicePackage.Name,
                        PackagePrice = i.PackagePrice,
                        PerformedQuantity = i.PerformedQuantity ?? 1,
                        OnlineAmount = i.OnlineAmount,
                        DurationMinutes = i.DurationMinutes,
                        CommissionPercent = i.CommissionPercent,
                        ProviderShare = i.ProviderShare,
                        SiteShare = i.SiteShare,
                        Status = i.Status,
                        StatusReason = i.StatusReason,
                        RefundAmount = i.RefundAmount,
                        AddedAfterPayment = i.AddedAfterPayment,
                    },
                })
                .TagWith("Pastil.ClinicReserve.Items")
                .ToListAsync();
            var byReserve = items.ToLookup(i => i.ClinicReserveId, i => i.Item);
            foreach (var row in reserves)
            {
                row.Items = byReserve[row.Id].OrderBy(i => i.Id).ToList();
                if (row.Status == (int)ClinicReserveStatusEnum.Complete && !row.IsCancel)
                    continue;

                foreach (var item in row.Items)
                {
                    item.ProviderShare = 0;
                    item.SiteShare = 0;
                }
            }
        }

        private static void Finish(ClinicReserveVDto row, DateTime now) =>
            row.FreeCancelAvailable = row.IsReserved && !row.IsCancel && row.Status != (int)ClinicReserveStatusEnum.Complete
                                      && ClinicReserveRules.IsRefundableCancel(now, row.DoDate, row.RescheduleCount);

        private static BaseResultDto<ClinicReserveVDto> Fail(string message) => new BaseResultDto<ClinicReserveVDto>(false, message, null);

        private async Task SafeAsync(Func<Task> action, long reserveId, string name)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Post-commit action {Action} failed for clinic reserve {ReserveId}.", name, reserveId);
            }
        }
    }
}
