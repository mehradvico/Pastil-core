using Application.Common.Dto.Result;
using Application.Services.ReservationCancellationSrv;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Enumerable.Message;
using Application.Common.Helpers;
using Application.Common.Helpers.Iface;
using Application.Common.Interface;
using Application.Common.Service;
using Application.Services.Accounting.ScoreTransactionSrv.Iface;
using Application.Services.CommonSrv.PushNotificationSrv;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Order.RebateSrv.Iface;
using Application.Services.Order.PaymentSrv;
using Application.Services.PansionSrvs.PansionReserveSrv.Dto;
using Application.Services.PansionSrvs.PansionReserveSrv.Iface;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Application.Services.Setting.CodeSrv.Iface;
using Application.Services.Setting.MessageSenderSrv.Iface;
using Application.Services.Setting.NoticeSrv;
using Application.Services.Setting.NoticeSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Entities.Entities.PansionField;
using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.PansionSrvs.PansionReserveSrv
{
    public class PansionReserveService : CommonSrv<PansionReserve, PansionReserveDto>, IPansionReserveService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly ICodeService _codeService;
        private readonly INoticeService _notificationService;
        private readonly IMessageSenderService _messageSender;
        private readonly ICurrentUserHelper _currentUser;
        private readonly IAdminSettingHelper _adminSettingHelper;
        private readonly IRebateService _rebateService;
        private readonly IWalletService _walletService;
        private readonly IPushNotificationService _pushNotificationService;
        private readonly IScoreTransactionService _scoreService;
        private readonly IClubPointIntegrationService _clubPointIntegrationService;
        private readonly ILogger<PansionReserveService> _logger;
        private readonly Application.Services.TripSrv.TripSrv.Iface.ITripService _tripService;
        public PansionReserveService(IDataBaseContext _context, IPushNotificationService pushNotificationService, IMapper mapper, IWalletService walletService,
            IRebateService rebateService, IAdminSettingHelper adminSettingHelper, ICodeService codeService, IMessageSenderService messageSender,
            ICurrentUserHelper currentUser, INoticeService notificationService, IScoreTransactionService scoreService,
            IClubPointIntegrationService clubPointIntegrationService, ILogger<PansionReserveService> logger,
            Application.Services.TripSrv.TripSrv.Iface.ITripService tripService) : base(_context, mapper)
        {
            this._tripService = tripService;
            this._context = _context;
            this.mapper = mapper;
            this._codeService = codeService;
            this._messageSender = messageSender;
            this._currentUser = currentUser;
            this._notificationService = notificationService;
            this._adminSettingHelper = adminSettingHelper;
            this._rebateService = rebateService;
            this._walletService = walletService;
            this._pushNotificationService = pushNotificationService;
            this._scoreService = scoreService;
            this._clubPointIntegrationService = clubPointIntegrationService;
            this._logger = logger;
        }
        public async Task<BaseResultDto<PansionReserveVDto>> FindAsyncVDto(long id, long? bookerId = null, long? ownerUserId = null)
        {
            var query = _context.PansionReserves.Include(s => s.Pansion).Include(s => s.Status).Include(s => s.Booker).Include(s => s.UserPet).Include(s => s.Rebate).Where(s => s.Id == id);
            if (bookerId.HasValue)
                query = query.Where(s => s.BookerId == bookerId.Value);
            if (ownerUserId.HasValue)
            {
                var owned = Application.Services.PansionSrvs.PansionOwnershipSrv.PansionOwnershipService.OwnedPansionIds(_context, ownerUserId.Value, approvedOnly: false);
                query = query.Where(s => s.IsReserved && owned.Contains(s.PansionId));
            }
            var item = await query.FirstOrDefaultAsync();
            if (item != null)
            {
                var vdto = mapper.Map<PansionReserveVDto>(item);
                var trips = await Application.Services.TripSrv.TripSrv.LinkedPetResanTripHelper.ForPansionReservesAsync(_context, new[] { vdto.Id });
                vdto.PetResanTrip = trips.TryGetValue(vdto.Id, out var trip) ? trip : null;
                vdto.TotalPrice = vdto.PaymentPrice + (vdto.PetResanTrip?.Payable() ?? 0);
                if (ownerUserId.HasValue)
                {
                    vdto.PetResanTrip?.HideAmounts();
                    vdto.TotalPrice = vdto.PaymentPrice;
                }
                return new BaseResultDto<PansionReserveVDto>(true, vdto);
            }
            return new BaseResultDto<PansionReserveVDto>(false, mapper.Map<PansionReserveVDto>(item));
        }

        public PansionReserveSearchDto Search(PansionReserveInputDto baseSearchDto)
        {
            var model = _context.PansionReserves.Include(s => s.Pansion).Include(s => s.Status).Include(s => s.Booker).Include(s => s.UserPet).AsQueryable();

            if (baseSearchDto.BookerId.HasValue)
            {
                model = model.Where(s => s.BookerId == baseSearchDto.BookerId.Value);
            }
            if (!string.IsNullOrWhiteSpace(baseSearchDto.Q))
            {
                var queryText = baseSearchDto.Q.Trim();
                model = model.Where(s => s.ReserveCode == queryText ||
                    s.Booker.FirstName.Contains(queryText) ||
                    s.Booker.LastName.Contains(queryText) ||
                    s.Booker.Mobile.Contains(queryText));
            }
            if (baseSearchDto.PansionId.HasValue)
            {
                model = model.Where(s => s.PansionId == baseSearchDto.PansionId.Value);
            }
            if (baseSearchDto.UserPetId.HasValue)
            {
                model = model.Where(s => s.UserPetId == baseSearchDto.UserPetId.Value);
            }
            if (baseSearchDto.ProviderId.HasValue)
            {
                model = model.Where(s => s.Pansion.ProviderId == baseSearchDto.ProviderId.Value);
            }
            if (baseSearchDto.OwnerUserId.HasValue)
            {
                var owned = Application.Services.PansionSrvs.PansionOwnershipSrv.PansionOwnershipService.OwnedPansionIds(_context, baseSearchDto.OwnerUserId.Value, approvedOnly: false);
                model = model.Where(s => s.IsReserved && owned.Contains(s.PansionId));
            }
            if (baseSearchDto.StatusId.HasValue)
            {
                model = model.Where(s => s.StatusId == baseSearchDto.StatusId.Value);
            }
            if (baseSearchDto.IsDaycare.HasValue)
            {
                model = baseSearchDto.IsDaycare.Value
                    ? model.Where(s => s.SchoolCreateDate != null)
                    : model.Where(s => s.SchoolCreateDate == null);
            }
            switch (baseSearchDto.SortBy)
            {
                case Common.Enumerable.SortEnum.New:
                    {
                        model = model.OrderByDescending(s => s.Id);
                        break;
                    }
                case Common.Enumerable.SortEnum.Old:
                    {
                        model = model.OrderBy(s => s.Id);
                        break;
                    }
                default:
                    break;
            }
            return new PansionReserveSearchDto(baseSearchDto, model, mapper);
        }

        public override BaseResultDto UpdateDto(PansionReserveDto dto)
        {
            if (dto.IsReserved || (dto.StatusId != 0 && dto.StatusId != (long)PansionReserveStatusEnum.PansionReserveState_Registered))
                return new BaseResultDto(false, Resource.Notification.PansionReserveStatusInvalid);

            using var tx = _context.BeginTransactionAsync(IsolationLevel.Serializable).GetAwaiter().GetResult();
            _context.AcquireTransactionLockAsync($"reserve-edit:pansion:{dto.Id}").GetAwaiter().GetResult();
            var locked = _context.PansionReserves.AsNoTracking().Any(r => r.Id == dto.Id
                && (r.IsCancel || r.IsReserved || r.Permitted || r.DoneDate != null || r.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete));
            if (locked) return new BaseResultDto(false, Resource.Notification.ThisReserveIsCompleted);
            var result = base.UpdateDto(dto);
            if (result.IsSuccess) tx.Commit();
            return result;
        }

        protected override void OnBeforeUpdateSave(PansionReserve item)
        {
            // ویرایش مشخصات رزرو نباید وضعیت پرداخت یا مبالغ محاسبه‌شده را بازنویسی کند.
            var entry = _context.Entry(item);
            entry.Property(nameof(PansionReserve.ReserveCode)).IsModified = false;
            entry.Property(nameof(PansionReserve.CreateDate)).IsModified = false;
            entry.Property(nameof(PansionReserve.StatusId)).IsModified = false;
            entry.Property(nameof(PansionReserve.IsReserved)).IsModified = false;
            entry.Property(nameof(PansionReserve.Price)).IsModified = false;
            entry.Property(nameof(PansionReserve.PaymentPrice)).IsModified = false;
            entry.Property(nameof(PansionReserve.FromWallet)).IsModified = false;
            entry.Property(nameof(PansionReserve.WalletPrice)).IsModified = false;
            entry.Property(nameof(PansionReserve.Discount)).IsModified = false;
            entry.Property(nameof(PansionReserve.RebateId)).IsModified = false;
            entry.Property(nameof(PansionReserve.RebatePrice)).IsModified = false;
            entry.Property(nameof(PansionReserve.PetDiseaseIsInfectious)).IsModified = false;
        }

        public override async Task<BaseResultDto<PansionReserveDto>> InsertAsyncDto(PansionReserveDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<PansionReserveDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                {
                    return modelCheker;
                }
                else
                {
                    if (await Application.Services.ReserveDebtSrv.ReserveDebtRules.IsLockedAsync(_context, dto.BookerId, DateTime.Now))
                        return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.UnpaidDebtLocked, dto);

                    var item = mapper.Map<PansionReserve>(dto);
                    item.RebateId = null;
                    item.RebatePrice = 0;
                    item.Discount = 0;
                    item.FromWallet = false;
                    item.WalletPrice = 0;
                    item.CancelDetail = null;
                    item.CancelDate = null;
                    item.IsCancel = false;
                    item.CreateDate = DateTime.Now;
                    item.ReserveCode = PaymentCodeGenerator.Create(
                        PaymentCallbackTypeEnum.PansionReserve,
                        item.CreateDate,
                        await _context.GetNextBusinessCodeNumberAsync());
                    item.IsReserved = false;
                    var pansion = await _context.Pansions.FirstOrDefaultAsync(s =>
                        s.Id == dto.PansionId && s.Active && s.Approve && !s.Deleted);
                    var userPet = await _context.UserPets.FirstOrDefaultAsync(s =>
                        s.Id == dto.UserPetId && s.UserId == dto.BookerId);
                    if (pansion == null || userPet == null)
                    {
                        return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.InvalidData, dto);
                    }

                    var hasSchoolInputs = !string.IsNullOrWhiteSpace(dto.StartTime) && !string.IsNullOrWhiteSpace(dto.EndTime) && dto.SchoolCreateDate.HasValue;
                    var hasPansionInputs = dto.FromDate.HasValue && dto.ToDate.HasValue;
                    var requiresNonInfectiousDisease = pansion.IsNonInfectiousCare && hasPansionInputs;
                    var petHasSpecificDisease = !string.IsNullOrWhiteSpace(userPet.SpecificDisease);
                    if (requiresNonInfectiousDisease && (!petHasSpecificDisease || dto.PetDiseaseIsInfectious != false))
                    {
                        return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.PansionRequiresDeclaredNonInfectiousDisease, dto);
                    }
                    if (!requiresNonInfectiousDisease && !pansion.IsInfectious && (petHasSpecificDisease || dto.PetDiseaseIsInfectious == true))
                    {
                        return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.PansionRequiresInfectiousForSickPet, dto);
                    }
                    if (!petHasSpecificDisease && pansion.IsInfectious)
                    {
                        return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.InfectiousPansionOnlyAcceptsSickPets, dto);
                    }
                    if (pansion.IsInfectious && dto.PetDiseaseIsInfectious == false)
                    {
                        return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.PansionNonInfectiousDiseaseRequiresMatchingCare, dto);
                    }
                    item.PetDiseaseIsInfectious = petHasSpecificDisease ? dto.PetDiseaseIsInfectious : null;

                    var pansionPets = await _context.PansionPets.AsNoTracking()
                        .Where(s => s.PansionId == pansion.Id && !s.Deleted)
                        .ToListAsync();
                    var petMatch = PansionReserveRules.MatchPetRate(pansionPets, userPet.PetId, userPet.Size, out var petRate);
                    if (petMatch == PansionReserveRules.PetRateMatch.PetNotAccepted)
                    {
                        return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.PansionPetTypeNotAccepted, dto);
                    }
                    if (petMatch == PansionReserveRules.PetRateMatch.SizeNotAccepted)
                    {
                        return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.PansionPetSizeNotAccepted, dto);
                    }
                    if (!ReservationScheduleValidator.IsPansionModeValid(
                            pansion.IsDaycare,
                            hasSchoolInputs,
                            hasPansionInputs))
                    {
                        return new BaseResultDto<PansionReserveDto>(
                            false,
                            pansion.IsDaycare == true
                                ? Resource.Notification.PansionSchoolModeRequiresFullTimeRange
                                : pansion.IsDaycare == false
                                    ? Resource.Notification.PansionDailyModeRequiresFullDateRange
                                    : Resource.Notification.PansionActivityTypeNotSpecified,
                            dto);
                    }

                    if (hasSchoolInputs)
                    {
                        item.FromDate = null;
                        item.ToDate = null;

                        if (!TimeSpan.TryParseExact(dto.StartTime, "hh\\:mm", CultureInfo.InvariantCulture, out var startTime) ||
                            !TimeSpan.TryParseExact(dto.EndTime, "hh\\:mm", CultureInfo.InvariantCulture, out var endTime))
                        {
                            return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.InvalidTimeFormat, dto);
                        }

                        if (startTime >= endTime)
                        {
                            return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.ToTimeMustBeBiggerThanFromTime, dto);
                        }
                        if (!PansionReserveRules.IsWithinWorkingHours(pansion.OpenHour, pansion.CloseHour, startTime, endTime))
                        {
                            return new BaseResultDto<PansionReserveDto>(
                                false,
                                string.Format(Resource.Pattern.PansionOutsideWorkingHours, pansion.OpenHour, pansion.CloseHour),
                                dto);
                        }
                        var schoolStartDateTime = dto.SchoolCreateDate.Value.Date.Add(startTime);
                        if (schoolStartDateTime < VenueBookingDates.TehranNow().AddHours(2))
                        {
                            return new BaseResultDto<PansionReserveDto>(
                                false,
                                Resource.Notification.PansionDaycareMinimumLead,
                                dto);
                        }

                        item.HourCount = PansionReserveRules.DaycareHourCount(startTime, endTime);
                        item.DayCount = 0;

                        var hourPrice = PansionReserveRules.HourPrice(pansion, petRate);
                        if (hourPrice <= 0)
                        {
                            return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.PansionModeNotOffered, dto);
                        }
                        item.Price = hourPrice * item.HourCount;
                        item.PaymentPrice = item.Price;
                    }

                    if (hasPansionInputs)
                    {
                        item.StartTime = null;
                        item.EndTime = null;
                        item.SchoolCreateDate = null;

                        var from = dto.FromDate.Value.Date;
                        var to = dto.ToDate.Value.Date;

                        if (to <= from)
                        {
                            return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.PansionCheckoutMustBeAfterCheckin, dto);
                        }
                        if (from < VenueBookingDates.EarliestBookingDay(1))
                            return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.VenueReserveFromTomorrow, dto);

                        item.FromDate = from;
                        item.ToDate = to;
                        item.DayCount = PansionReserveRules.NightCount(from, to);
                        item.HourCount = 0;

                        var nightPrice = PansionReserveRules.NightPrice(pansion, petRate);
                        if (nightPrice <= 0)
                        {
                            return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.PansionModeNotOffered, dto);
                        }
                        item.Price = nightPrice * item.DayCount;
                        item.PaymentPrice = item.Price;
                    }

                    var status = await _codeService.GetIdByLabelAsync(PansionReserveStatusEnum.PansionReserveState_Registered.ToString());
                    item.StatusId = status;
                    await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
                    var hasOverlap = hasSchoolInputs
                        ? await _context.PansionReserves.AnyAsync(s =>
                            s.PansionId == item.PansionId &&
                            s.UserPetId == item.UserPetId &&
                            s.IsReserved &&
                            !s.IsCancel &&
                            s.SchoolCreateDate == item.SchoolCreateDate &&
                            string.Compare(s.StartTime, item.EndTime) < 0 &&
                            string.Compare(s.EndTime, item.StartTime) > 0)
                        : await _context.PansionReserves.AnyAsync(s =>
                            s.PansionId == item.PansionId &&
                            s.UserPetId == item.UserPetId &&
                            s.IsReserved &&
                            !s.IsCancel &&
                            s.FromDate < item.ToDate &&
                            s.ToDate > item.FromDate);
                    if (hasOverlap)
                    {
                        await transaction.RollbackAsync();
                        return new BaseResultDto<PansionReserveDto>(false, Resource.Notification.HaveBeenReserved, dto);
                    }
                    await _context.PansionReserves.AddAsync(item);
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    return new BaseResultDto<PansionReserveDto>(true, mapper.Map<PansionReserveDto>(item));
                }

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Creating pansion reserve failed for pansion {PansionId} and booker {BookerId}.", dto?.PansionId, dto?.BookerId);
                return new BaseResultDto<PansionReserveDto>(isSuccess: false, val: Resource.Notification.Unsuccess, data: dto);
            }
        }

        private async Task QueuePaidRegistrationPushesAsync(PansionReserve reserve)
        {
            await RunPostCommitActionAsync(() => _pushNotificationService.SendPushAsync(
                PushTypeEnum.PushRegisterPansionUser, reserve.BookerId,
                token1: reserve.Booker?.FirstName, token2: reserve.Pansion.Name),
                reserve.Id, "paid pansion reservation customer push");

            await ReservationAdminPush.SendAsync(_context, _pushNotificationService, _logger,
                PushTypeEnum.PushRegisterPansionAdmin, reserve.Id, reserve.SchoolCreateDate.HasValue ? "مهد پت" : "پانسیون",
                $"{reserve.Booker?.FirstName} {reserve.Booker?.LastName}".Trim(), reserve.Pansion.Name);

            await RunPostCommitActionAsync(async () =>
            {
                var ownerId = await _context.Pansions.AsNoTracking()
                    .Where(p => p.Id == reserve.PansionId)
                    .Select(p => p.Provider != null ? (long?)p.Provider.UserId : null)
                    .FirstOrDefaultAsync();
                if (!ownerId.HasValue) return;
                var petName = await _context.UserPets.AsNoTracking()
                    .Where(p => p.Id == reserve.UserPetId).Select(p => p.Pet.Name).FirstOrDefaultAsync();
                await _pushNotificationService.SendPushAsync(PushTypeEnum.PushPansionReserveApprovalRequired, ownerId.Value,
                    token1: reserve.Pansion.Name, token2: petName, token3: reserve.Id.ToString());
            }, reserve.Id, "pansion reserve approval request push");
        }

        private async Task QueuePaidRegistrationSmsAsync(PansionReserve reserve)
        {
            var dateOnly = (reserve.SchoolCreateDate ?? reserve.FromDate)?.ToJalaliDate();
            var reference = reserve.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var ownerMobile = await _context.Pansions.AsNoTracking().Where(p => p.Id == reserve.PansionId)
                .Select(p => p.Provider == null ? null : p.Provider.User.Mobile).FirstOrDefaultAsync();
            var sendDate = DateTime.Now;

            await RunPostCommitActionAsync(() => _messageSender.SendMessageAsync(
                MessageTypeEnum.PansionReserveForUser, reserve.Booker?.Mobile, null,
                token1: reserve.Pansion.Name, token2: dateOnly, token5: reference, sendDate: sendDate),
                reserve.Id, "paid pansion reservation customer SMS");

            await RunPostCommitActionAsync(() => _messageSender.SendMessageAsync(
                MessageTypeEnum.PansionReserveForPansion, ownerMobile, null,
                token1: reserve.Pansion.Name, token2: reserve.Booker?.LastName, token3: dateOnly,
                token5: reference, sendDate: sendDate), reserve.Id, "paid pansion reservation provider SMS");

            await Application.Services.Setting.SmsSrv.AdminRegistrationSms.QueueReservationAsync(
                _context, _logger, MessageTypeEnum.AdminNewPansionReserve, reserve.Id);
        }

        private Task EnsureRegistrationNoticeAsync(PansionReserve reserve) =>
            RunPostCommitActionAsync(async () =>
            {
                var result = await _notificationService.CreateAsync(new NoticeCreateDto
                {
                    Label = NoticeTypeLabels.PansionReserveRegistered,
                    ActorUserId = reserve.BookerId,
                    ReferenceType = "PansionReserve",
                    ReferenceId = reserve.Id,
                    DeduplicationKey = $"{NoticeTypeLabels.PansionReserveRegistered}:{reserve.Id}:{reserve.ReserveCode}",
                    Metadata = new Dictionary<string, string>
                    {
                        { "userName", $"{reserve.Booker.FirstName} {reserve.Booker.LastName}".Trim() },
                        { "pansionName", reserve.Pansion.Name },
                        { "reserveDate", (reserve.SchoolCreateDate ?? reserve.FromDate)?.ToJalaliDate() ?? string.Empty },
                        { "mobile", reserve.Booker.Mobile }
                    }
                });
                if (!result.IsSuccess)
                    _logger.LogWarning("Admin registration notice was not created for pansion reserve {ReserveId}.", reserve.Id);
            }, reserve.Id, "admin notice");

        internal static DateTime? ReserveStartAt(PansionReserve reserve)
        {
            if (reserve.SchoolCreateDate.HasValue &&
                ReservationScheduleValidator.TryGetServiceStartDateTime(reserve.SchoolCreateDate.Value, reserve.StartTime, out var startAt))
                return startAt;
            return reserve.FromDate;
        }

        private async Task RunPostCommitActionAsync(Func<Task> action, long reserveId, string actionName)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Post-commit action {ActionName} failed for pansion reserve {ReserveId}.", actionName, reserveId);
            }
        }

        public async Task<BaseResultDto> PansionReservePaymentCallback(long? reserveId, bool fromWallet = false)
        {
            if (_context.CurrentTransaction != null)
                return await PansionReservePaymentCallbackCoreAsync(reserveId, fromWallet);

            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            var result = await PansionReservePaymentCallbackCoreAsync(reserveId, fromWallet);
            if (result.IsSuccess)
                await transaction.CommitAsync();
            else
                await transaction.RollbackAsync();
            return result;
        }

        private async Task<BaseResultDto> PansionReservePaymentCallbackCoreAsync(long? reserveId, bool fromWallet)
        {
            try
            {
                var reserve = await _context.PansionReserves.Include(s => s.Booker).Include(s => s.Pansion).Include(s => s.Rebate).AsTracking().FirstOrDefaultAsync(s => s.Id == reserveId);
                if (reserve == null)
                    return new BaseResultDto(false, Resource.Notification.NothingFound);
                if (reserve.IsReserved)
                    return new BaseResultDto(true);
                if (reserve.IsCancel)
                    return new BaseResultDto(false, Resource.Notification.PaymentTargetCancelled);

                var callbackId = reserve.Id.ToString(CultureInfo.InvariantCulture);
                if (!await _context.Payments.AsNoTracking().AnyAsync(p =>
                    p.CallBackTypeLabel == nameof(PaymentCallbackTypeEnum.PansionReserve) && p.CallBackId == callbackId &&
                    p.UserId == reserve.BookerId && p.IsSuccess == true && p.AppliedDate == null))
                    return new BaseResultDto(false, Resource.Notification.PaymentNotCompletedAtGateway);

                var reserveDay = reserve.FromDate ?? reserve.SchoolCreateDate;
                if (reserveDay.HasValue && reserveDay.Value.Date < DateTime.Today)
                    return new BaseResultDto(false, Resource.Notification.PansionReserveDatePassed);

                var hasOverlap = reserve.SchoolCreateDate.HasValue
                    ? await _context.PansionReserves.AsNoTracking().AnyAsync(s =>
                        s.Id != reserve.Id &&
                        s.PansionId == reserve.PansionId &&
                        s.UserPetId == reserve.UserPetId &&
                        s.IsReserved &&
                        !s.IsCancel &&
                        s.SchoolCreateDate == reserve.SchoolCreateDate &&
                        string.Compare(s.StartTime, reserve.EndTime) < 0 &&
                        string.Compare(s.EndTime, reserve.StartTime) > 0)
                    : await _context.PansionReserves.AsNoTracking().AnyAsync(s =>
                        s.Id != reserve.Id &&
                        s.PansionId == reserve.PansionId &&
                        s.UserPetId == reserve.UserPetId &&
                        s.IsReserved &&
                        !s.IsCancel &&
                        s.FromDate < reserve.ToDate &&
                        s.ToDate > reserve.FromDate);

                if (hasOverlap)
                {
                    return new BaseResultDto(false, Resource.Notification.HaveBeenReserved);
                }

                await _clubPointIntegrationService.CapturePaymentAsync(reserve.BookerId, ClubPointSourceTypeEnum.PansionReservation, reserve.Id.ToString(),
                    reserve.Price, Application.Services.PastilClubSrvs.LoyaltySrv.ClubPaymentAmounts.Commission(reserve.Price, PansionCommissionPercent(reserve, reserve.Pansion)),
                    Application.Services.PastilClubSrvs.LoyaltySrv.ClubPaymentAmounts.PastilCoupon(reserve.Rebate, reserve.RebatePrice), reserve.PaymentPrice);

                if (fromWallet && reserve.FromWallet && reserve.WalletPrice > 0)
                {
                    var walletItem = new WalletDto()
                    {
                        Painding = false,
                        Amount = reserve.WalletPrice,
                        UserId = reserve.Booker.Id,
                        PansionReserveId = reserve.Id
                    };
                    var walletResult = await _walletService.InsertUpdatePansionReserveAsync(walletItem, true);
                    if (!walletResult.IsSuccess)
                        return new BaseResultDto(false);
                }
                if (reserve.Rebate != null)
                {
                    _rebateService.IncreaseUseCount(reserve);
                }
                reserve.IsReserved = true;

                var paidStatus = await _codeService.GetIdByLabelAsync(PansionReserveStatusEnum.PansionReserveState_Paid.ToString());
                reserve.StatusId = paidStatus;

                reserve.OwnerDecision = (int)PansionReserveOwnerDecisionEnum.Pending;
                reserve.OwnerDecisionDate = null;
                reserve.OwnerDecisionReason = null;
                reserve.OwnerApprovalDeadline = PansionReserveApprovalRules.Deadline(DateTime.Now, ReserveStartAt(reserve));

                await UpdatePansionReserveCommissionDto(reserve);

                double scoreRatio = 10000;
                double earnedScore = Math.Floor(reserve.PaymentPrice / scoreRatio);

                if (earnedScore > 0)
                {
                    await _scoreService.AddScoreAsync(
                        userId: reserve.BookerId,
                        amount: earnedScore,
                        type: ScoreTransactionType.ScoreTransactionType_PansionReserve,
                        referenceId: reserve.Id.ToString()
                    );
                }

                await _context.SaveChangesAsync();

                await EnsureRegistrationNoticeAsync(reserve);
                await QueuePaidRegistrationSmsAsync(reserve);
                await QueuePaidRegistrationPushesAsync(reserve);

                return new BaseResultDto(true, Resource.Notification.Success);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Pansion reserve payment callback failed for reserve {ReserveId}.", reserveId);
                return new BaseResultDto(false);
            }
        }

        public Task UpdatePansionReserveCommissionDto(PansionReserve item)
        {
            if (item == null || item.Pansion == null)
                return Task.CompletedTask;

            var funded = VenueFundedRebateRules.IsFundedBy(item.Rebate, ClubRewardTargetTypeEnum.Pansion, item.PansionId);
            var commissionBase = funded ? item.Price : item.PaymentPrice;
            var siteShare = (double)((decimal)commissionBase * PansionCommissionPercent(item, item.Pansion) / 100m);
            (item.ProviderShare, item.SiteShare) = funded
                ? VenueFundedRebateRules.Split(item.Price, item.RebatePrice, siteShare, VenueFundedRebateRules.SitePercent(item.Rebate))
                : (item.PaymentPrice - siteShare, siteShare);

            return Task.CompletedTask;
        }
        private static decimal PansionCommissionPercent(PansionReserve reserve, Pansion pansion) =>
            reserve.HourCount > 0 && reserve.DayCount == 0
                ? VenueCommission.Resolve(pansion.HourlyCommissionPercent, pansion.CommissionPercent)
                : VenueCommission.Resolve(pansion.DailyCommissionPercent, pansion.CommissionPercent);
        public async Task<BaseResultDto> UpdatePansionReserveCancelDto(PansionReserveCancelDto dto)
        {
            await using var tx = dto.IsCancel && _context.CurrentTransaction == null
                ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null;
            if (dto.IsCancel) await ReservationCancellationCases.LockAsync(_context, "pansion", dto.Id);
            var model = await _context.PansionReserves.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id);

            if (model == null)
            {
                return new BaseResultDto<PansionReserveCancelDto>(false, Resource.Notification.NothingFound, dto);
            }

            var isAdmin = _currentUser.CurrentUser.RoleEnum == RoleEnum.Admin.ToString() ||
                await _context.Roles
                    .Where(r => r.Id == _currentUser.CurrentUser.RoleId)
                    .SelectMany(r => r.Permissions)
                    .AnyAsync(p => !p.Deleted && p.Area == "Admin");

            if (!isAdmin)
            {
                return new BaseResultDto<PansionReserveCancelDto>(false, Resource.Notification.AccessDenied, dto);
            }

            if ((model.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Paid || model.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete)
                && (_currentUser.CurrentUser.RoleId != (long)RoleEnum.Admin || _currentUser.CurrentUser.RoleId == (long)RoleEnum.Customer))
            {
                return new BaseResultDto<PansionReserveCancelDto>(false, Resource.Notification.YouCanNotCancelThisReservation, dto);
            }
            if (dto.IsCancel)
            {
                if (model.IsCancel)
                    return new BaseResultDto<PansionReserveCancelDto>(true, mapper.Map<PansionReserveCancelDto>(model));

                var error = PansionReserveRules.AdminCancellationError(model, dto.IsReserved, dto.CancelDetail);
                if (error != null)
                    return new BaseResultDto<PansionReserveCancelDto>(false, error, dto);

                if (!model.IsReserved)
                {
                    var paymentBlock = await GuardFinancialChangeAsync(model.Id);
                    if (paymentBlock != null)
                        return paymentBlock;
                    var discarded = await _tripService.DiscardBundledTripAsync(PaymentCallbackTypeEnum.PansionReserve, model.Id, model.BookerId);
                    if (!discarded.IsSuccess)
                        return discarded;
                }
                model.IsCancel = true;
                model.CancelDetail = dto.CancelDetail.Trim();
                model.CancelDate = DateTime.Now;
                await ReservationCancellationCases.CloseForCancellationAsync(_context, "pansion", model.Id);
            }
            await _context.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();

            if (dto.IsCancel && model.IsReserved)
            {
                await _clubPointIntegrationService.PansionReserveReversedAsync(model.BookerId, model.Id);
                await _tripService.CancelLinkedTripForPansionReserveAsync(model.Id);
            }

            return new BaseResultDto<PansionReserveCancelDto>(true, mapper.Map<PansionReserveCancelDto>(model));
        }

        public async Task<BaseResultDto> UpdatePansionReserveStatusDto(PansionReserveStatusDto dto, long? ownerUserId = null)
        {
            var item = await _context.PansionReserves
                .Include(s => s.Booker)
                .Include(s => s.Pansion)
                .FirstOrDefaultAsync(s => s.Id == dto.Id);

            if (item == null)
                return new BaseResultDto<PansionReserveStatusDto>(false, Resource.Notification.NothingFound, dto);

            if (ownerUserId.HasValue && !await Application.Services.PansionSrvs.PansionOwnershipSrv.PansionOwnershipService.OwnedPansionIds(_context, ownerUserId.Value).AnyAsync(id => id == item.PansionId))
                return new BaseResultDto<PansionReserveStatusDto>(false, Resource.Notification.AccessDenied, dto);

            if (!item.IsReserved || item.IsCancel ||
                (dto.StatusId != (long)PansionReserveStatusEnum.PansionReserveState_Paid &&
                 dto.StatusId != (long)PansionReserveStatusEnum.PansionReserveState_Complete))
            {
                return new BaseResultDto<PansionReserveStatusDto>(false, Resource.Notification.PansionReserveStatusInvalid, dto);
            }
            if (ownerUserId.HasValue &&
                !(item.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Paid &&
                  dto.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete))
            {
                return new BaseResultDto<PansionReserveStatusDto>(false, Resource.Notification.PansionReserveStatusInvalid, dto);
            }
            if (dto.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete &&
                !PansionReserveApprovalRules.CanComplete(item.OwnerDecision))
            {
                return new BaseResultDto<PansionReserveStatusDto>(false, Resource.Notification.PansionReserveAwaitingOwnerApproval, dto);
            }
            if (item.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete || item.DoneDate.HasValue)
                return new BaseResultDto(false, Resource.Notification.ThisReserveIsCompleted);
            var wasComplete = item.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete;
            if (dto.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete)
            {
                var completed = await new Application.Services.ReserveCompleteSrv.StaySchoolReserveCompletion(_context)
                    .CompleteAsync("pansion", item.Id, ownerUserId, dto.Completion);
                if (!completed.IsSuccess) return completed;
                item.StatusId = dto.StatusId;
            }
            if (dto.StatusId != (long)PansionReserveStatusEnum.PansionReserveState_Complete)
            {
                await using var statusTransaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
                await _context.AcquireTransactionLockAsync($"reserve-edit:pansion:{item.Id}");
                await _context.Entry(item).ReloadAsync();
                if (item.DoneDate.HasValue || item.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete || item.IsCancel)
                    return new BaseResultDto(false, Resource.Notification.ThisReserveIsCompleted);
                item.StatusId = dto.StatusId;
                await _context.SaveChangesAsync();
                await statusTransaction.CommitAsync();
            }

            if (dto.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete &&
                !wasComplete &&
                item.IsReserved &&
                !item.IsCancel)
            {
                await _clubPointIntegrationService.PansionReserveCompletedAsync(item.BookerId, item.Id);
                await RunPostCommitActionAsync(
                    () => _pushNotificationService.SendPushAsync(
                        PushTypeEnum.PushPansionReserveReviewReminder,
                        item.BookerId,
                        token1: item.Booker.FirstName,
                        token2: item.Pansion.Name,
                        token3: item.Id.ToString(),
                        sendDate: DateTime.Now.AddHours(12)),
                    item.Id,
                    "pansion reserve review reminder");
            }

            return new BaseResultDto<PansionReserveStatusDto>(true, mapper.Map<PansionReserveStatusDto>(item));
        }



        public async Task<BaseResultDto> SetRebateCodeAsyncDto(PansionReserveRebateCodeDto dto)
        {
            var item = await _context.PansionReserves.AsTracking().FirstOrDefaultAsync(s =>
                s.Id == dto.Id &&
                s.BookerId == _currentUser.CurrentUser.UserId &&
                !s.IsReserved && !s.IsCancel &&
                s.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Registered);

            if (item == null)
            {
                return new BaseResultDto<PansionReserveRebateCodeDto>(false, Resource.Notification.NothingFound, dto);
            }
            if (string.IsNullOrEmpty(dto.RebateCode))
            {
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.Unsuccess);
            }
            var financialLock = await GuardFinancialChangeAsync(item.Id);
            if (financialLock != null)
                return financialLock;
            var originalPrice = item.Price;
            var rebate = _rebateService.GetRebateByCodeAsync(item, dto.RebateCode);
            if (rebate.IsSuccess)
            {
                if (rebate.Data.TargetType == ClubRewardTargetTypeEnum.Pansion && rebate.Data.TargetId == item.PansionId)
                {
                    var pansion = await _context.Pansions.AsNoTracking().FirstAsync(s => s.Id == item.PansionId);
                    var siteShare = (double)((decimal)originalPrice * PansionCommissionPercent(item, pansion) / 100m);
                    if (!VenueFundedRebateRules.CanFund(originalPrice, rebate.Data.FinalPrice, siteShare, rebate.Data.SiteFundedPercent ?? 0m))
                        return new BaseResultDto(false, Resource.Notification.NotPossibleUseRebateCode);
                }
                item.Rebate = null;
                item.RebateId = rebate.Data.Id;
                item.RebatePrice = rebate.Data.FinalPrice;
                item.PaymentPrice = originalPrice - item.RebatePrice;
                if (item.PaymentPrice < 0)
                {
                    item.PaymentPrice = 0;
                }
                await UpdateWalletEstimateAsync(item);
                await _context.SaveChangesAsync();
                return new BaseResultDto(isSuccess: true, val: Resource.Notification.Success);
            }
            else
            {
                return new BaseResultDto(isSuccess: false, messages: rebate.Messages);
            }
        }

        public async Task<BaseResultDto> ClearRebateCodeAsync(long id)
        {
            var item = await _context.PansionReserves.AsTracking().FirstOrDefaultAsync(s =>
                s.Id == id && s.BookerId == _currentUser.CurrentUser.UserId && !s.IsReserved && !s.IsCancel);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var financialLock = await GuardFinancialChangeAsync(item.Id);
            if (financialLock != null)
                return financialLock;
            if (!item.RebateId.HasValue)
            {
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            }
            item.RebateId = null;
            item.PaymentPrice = item.Price;
            item.RebatePrice = 0;
            await UpdateWalletEstimateAsync(item);
            await _context.SaveChangesAsync();
            return new BaseResultDto(isSuccess: true, val: Resource.Notification.Success);
        }

        public async Task<BaseResultDto> SetWalletAsyncDto(PansionReserveWalletDto dto)
        {
            var item = await _context.PansionReserves.Include(s => s.Booker).AsTracking().FirstOrDefaultAsync(s =>
                s.Id == dto.Id && s.BookerId == _currentUser.CurrentUser.UserId && !s.IsCancel);
            if (item == null)
            {
                return new BaseResultDto<PansionReserveWalletDto>(false, Resource.Notification.NothingFound, dto);
            }
            var financialLock = await GuardFinancialChangeAsync(item.Id);
            if (financialLock != null)
                return financialLock;
            if (item.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete)
            {
                return new BaseResultDto<PansionReserveWalletDto>(false, Resource.Notification.ThisReserveIsCompleted, dto);
            }
            if (item.IsReserved || item.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Paid)
            {
                return new BaseResultDto<PansionReserveWalletDto>(false, Resource.Notification.ThisReserveIsPaid, dto);
            }
            item.FromWallet = dto.FromWallet;
            await UpdateWalletEstimateAsync(item);
            await _context.SaveChangesAsync();
            return new BaseResultDto(isSuccess: true, val: Resource.Notification.Success);
        }

        private async Task UpdateWalletEstimateAsync(PansionReserve item)
        {
            var balance = item.FromWallet
                ? await _walletService.GetSpendableAmountValueAsync(item.BookerId, ClubRewardTargetTypeEnum.Pansion, item.PansionId)
                : 0;
            item.WalletPrice = PaymentAmountHelper.GetWalletContribution(balance, item.PaymentPrice);
        }

        private Task<BaseResultDto> GuardFinancialChangeAsync(long reserveId)
        {
            return Application.Services.Order.PaymentSrv.PaymentAttemptRules.GuardUserRetryAsync(
                _context, PaymentCallbackTypeEnum.PansionReserve.ToString(), reserveId.ToString(),
                Resource.Notification.PaymentReserveAlreadyPaid);
        }

        public async Task<BaseResultDto<int>> ReserveCountAsync(long id)
        {
            var count = await _context.PansionReserves.CountAsync(s => s.PansionId == id && s.IsReserved && !s.IsCancel);
            return new BaseResultDto<int>(true, count);
        }

        public async Task<BaseResultDto> UpdatePermittedAsyncDto(long id)
        {
            var item = await _context.PansionReserves.AsTracking().FirstOrDefaultAsync(s => s.Id == id);
            item.Permitted = true;
            _context.PansionReserves.Update(item);
            await _context.SaveChangesAsync();
            return new BaseResultDto(isSuccess: true, val: Resource.Notification.Success);
        }
    }
}
