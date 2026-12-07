using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Enumerable.Message;
using Application.Common.Geography.Iface;
using Application.Common.Helpers;
using Application.Common.Helpers.Iface;
using Application.Common.Interface;
using Application.Common.Service;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Order.RebateSrv.Iface;
using Application.Services.GroomerSrvs.GroomerReserveSrv;
using Application.Services.Order.PaymentSrv;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Application.Services.Setting.CodeSrv.Iface;
using Application.Services.Setting.MessageSenderSrv.Iface;
using Application.Services.Setting.NoticeSrv;
using Application.Services.Setting.NoticeSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using Application.Services.TripSrv.PriceCalculationSrv.Iface;
using Application.Services.TripSrv.TripOptionSrv.Iface;
using Application.Services.TripSrv.TripSrv.Dto;
using Application.Services.TripSrv.TripSrv.Iface;
using AutoMapper;
using DocumentFormat.OpenXml.Office.CustomUI;
using Entities.Entities;
using Entities.Entities.GroomerField;
using Entities.Entities.PansionField;
using Entities.Entities.SchoolField;
using Entities.Entities.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using Persistence.Interface;
using System;
using System.Data;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.TripSrv.TripSrv
{
    public class TripService : CommonSrv<Trip, TripDto>, ITripService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IPriceCalculationService _priceCalculationService;
        private readonly ITripOptionService _tripOptionService;
        private readonly ICodeService _codeService;
        private readonly IMessageSenderService _messageSender;
        private readonly INoticeService _noticeService;
        private readonly IAdminSettingHelper _adminSettingHelper;
        private readonly IRebateService _rebateService;
        private readonly IWalletService _walletService;
        private readonly ICurrentUserHelper _currentUser;
        private readonly IPushNotificationService _pushNotificationService;
        private readonly IGeographyService _geographyService;
        private readonly Application.Common.DayToDate.Iface.IDayToDateService _dayToDateService;
        private readonly ILogger<TripService> _logger;
        public TripService(IDataBaseContext _context, IMapper mapper, IWalletService walletService, IRebateService rebateService, IAdminSettingHelper adminSettingHelper, IPriceCalculationService priceCalculationService, ITripOptionService tripOptionService, ICodeService codeService, IMessageSenderService messageSender, INoticeService noticeService, ICurrentUserHelper currentUser, IPushNotificationService pushNotificationService, IGeographyService geographyService, Application.Common.DayToDate.Iface.IDayToDateService dayToDateService, ILogger<TripService> logger) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            _priceCalculationService = priceCalculationService;
            _tripOptionService = tripOptionService;
            _codeService = codeService;
            _messageSender = messageSender;
            _noticeService = noticeService;
            _adminSettingHelper = adminSettingHelper;
            this._rebateService = rebateService;
            this._walletService = walletService;
            _currentUser = currentUser;
            _pushNotificationService = pushNotificationService;
            _geographyService = geographyService;
            _dayToDateService = dayToDateService;
            _logger = logger;
        }
        //public async Task<BaseResultDto<TripVDto>> UpdateVDtoAsync(TripVDto vDto)
        //{
        //    var current = _context.Trips.FirstOrDefault(s => s.Id == vDto.Id);
        //    if (current != null)
        //    {
        //        if (current.DriverStatusId != (long)DriverStatusEnum.DriverStatus_Requested || current.TripStatusId != (long)TripStatusEnum.TripStatus_Requested)
        //        {
        //            return new BaseResultDto<TripVDto>(false, val: Resource.Notification.Unsuccess, null);

        //        }
        //    }
        //    var item = mapper.Map<TripDto>(vDto);
        //    var update = UpdateDto(item);
        //    if (update.IsSuccess)
        //    {
        //        return await FindAsyncVDto(item.Id);
        //    }
        //    else
        //        return new BaseResultDto<TripVDto>(false, update.Messages, null);
        //}
        //public async Task<BaseResultDto> GetCurrentTripForDriverAsync(long driverId)
        //{
        //    var trip = await _context.Trips.Include(s => s.FromCity).Include(s => s.DriverStatus).Include(s => s.TripStatus).Include(s => s.Driver).FirstOrDefaultAsync(s => s.DriverId == driverId && s.IsOnline && s.DriverStatus.Label == DriverStatusEnum.DriverStatus_Accepted.ToString() && s.TripStatus.Label == TripStatusEnum.TripStatus_Accepted.ToString());
        //    return new BaseResultDto<TripVDto>(trip != null, mapper.Map<TripVDto>(trip));
        //}
        //public async Task<BaseResultDto<TripVDto>> GetCurrentTripForPassengerAsync(long passengerId, double minute = 10)
        //{
        //    var trip = await _context.Trips.Include(s => s.FromCity).Include(s => s.DriverStatus).Include(s => s.TripStatus).Include(s => s.Driver).FirstOrDefaultAsync(s => s.UserPet.UserId == passengerId
        //    && s.IsOnline
        //    && ((s.DriverStatusId == (long)DriverStatusEnum.DriverStatus_Accepted
        //    && s.TripStatusId == (long)TripStatusEnum.TripStatus_Accepted)
        //    || (s.DriverStatusId == (long)DriverStatusEnum.DriverStatus_Requested
        //    && s.TripStatusId == (long)TripStatusEnum.TripStatus_Requested && s.CreateDate.AddMinutes(minute) > DateTime.Now)));

        //    return new BaseResultDto<TripVDto>(trip != null, mapper.Map<TripVDto>(trip));
        //}

        public async Task<BaseResultDto<TripVDto>> FindAsyncVDto(long id)
        {
            var item = await TripDetailQueries.WithDetails(_context.Trips)
                .AsNoTracking().AsSplitQuery().FirstOrDefaultAsync(s => s.Id == id);
            if (item != null)
            {
                var detail = mapper.Map<TripVDto>(item);
                await AttachServiceInfoAsync(new[] { detail });
                return new BaseResultDto<TripVDto>(true, detail);
            }
            return new BaseResultDto<TripVDto>(false, mapper.Map<TripVDto>(item));
        }

        public override async Task<BaseResultDto<TripDto>> FindAsyncDto(long id)
        {
            var item = await _context.Trips.Include(s => s.FromCity).Include(s => s.TripStop).Include(s => s.TripOptions).Include(s => s.User).Include(s => s.UserPet).ThenInclude(s => s.Pet).Include(s => s.UserPet).ThenInclude(s => s.User).Include(s => s.DriverStatus).Include(s => s.TripStatus).Include(s => s.CancelReasonCode).Include(s => s.Driver).Include(s => s.TripPets).FirstOrDefaultAsync(s => s.Id == id);
            if (item != null)
            {
                return new BaseResultDto<TripDto>(true, mapper.Map<TripDto>(item));
            }
            return new BaseResultDto<TripDto>(false, mapper.Map<TripDto>(item));
        }

        public TripSearchDto Search(TripInputDto baseSearchDto)
        {
            var model = _context.Trips.Include(s => s.FromCity).Include(s => s.TripStop).Include(s => s.TripOptions).Include(s => s.User).Include(s => s.UserPet).ThenInclude(s => s.Pet).Include(s => s.UserPet).ThenInclude(s => s.User).Include(s => s.DriverStatus).Include(s => s.TripStatus)
                .Include(s => s.Driver).ThenInclude(d => d.ProfilePicture)
                .Include(s => s.Driver).ThenInclude(d => d.CertificatePicture)
                .Include(s => s.Driver).ThenInclude(d => d.VehicleCardPicture)
                .Include(s => s.TripPets).Include(s => s.VehicleType).AsQueryable();

            if (baseSearchDto.FromCityId.HasValue)
            {
                model = model.Where(s => s.FromCityId == baseSearchDto.FromCityId);
            }
            if (baseSearchDto.FromDate.HasValue)
            {
                model = model.Where(s => s.CreateDate >= baseSearchDto.FromDate);
            }
            if (baseSearchDto.ToDate.HasValue)
            {
                model = model.Where(s => s.CreateDate <= baseSearchDto.ToDate);
            }
            if (baseSearchDto.PassengerId.HasValue)
            {
                model = model.Where(s => s.UserPet.UserId == baseSearchDto.PassengerId);
            }
            if (baseSearchDto.DriverId.HasValue)
            {
                model = model.Where(s => s.DriverId == baseSearchDto.DriverId);
            }
            if (baseSearchDto.IsPaid.HasValue)
            {
                model = model.Where(s => s.IsPaid == baseSearchDto.IsPaid);
            }
            if (baseSearchDto.ManualPay.HasValue)
            {
                model = model.Where(s => s.ManualPayDate.HasValue);
            }
            if (baseSearchDto.DriverStatusId.HasValue)
            {
                model = model.Where(s => s.DriverStatusId == baseSearchDto.DriverStatusId);
            }
            if (baseSearchDto.TripStatusId.HasValue)
            {
                model = model.Where(s => s.TripStatusId == baseSearchDto.TripStatusId);
            }
            if (baseSearchDto.VehicleTypeId.HasValue)
            {
                model = model.Where(s => s.VehicleTypeId == baseSearchDto.VehicleTypeId);
            }
            if (baseSearchDto.Point != null)
            {
                var targetLocation = new Point(baseSearchDto.Point.x, baseSearchDto.Point.y) { SRID = 4326 }; // مثلاً یک نقطه در تهران
                model = model.Where(s => s.Origin.Distance(targetLocation) < baseSearchDto.Point.DistanceMeter);
            }
            if (baseSearchDto.ToMinute != null)
            {
                model = model.Where(s => s.CreateDate.AddMinutes(baseSearchDto.ToMinute.Value) < DateTime.Now);
            }
            if (baseSearchDto.ScheduledOrServiceOnly == true)
            {
                model = model.Where(s => s.ClinicReserveId != null || s.GroomerReserveId != null || s.CoachReserveId != null || s.PansionReserveId != null || s.SchoolReserveId != null
                    || s.ScheduledDepartureAt != null || s.PetResanServiceScheduleId != null);
            }
            switch (baseSearchDto.TripKind?.Trim().ToLowerInvariant())
            {
                case "instant":
                    model = model.Where(s => s.ClinicReserveId == null && s.GroomerReserveId == null && s.CoachReserveId == null && s.PansionReserveId == null && s.SchoolReserveId == null
                        && s.PetResanServiceScheduleId == null && s.ScheduledDepartureAt == null);
                    break;
                case "reserve":
                    model = model.Where(s => s.ClinicReserveId != null || s.GroomerReserveId != null || s.CoachReserveId != null || s.PansionReserveId != null || s.SchoolReserveId != null
                        || (s.PetResanServiceScheduleId == null && s.ScheduledDepartureAt != null));
                    break;
                case "service":
                    model = model.Where(s => s.PetResanServiceScheduleId != null
                        && s.ClinicReserveId == null && s.GroomerReserveId == null && s.CoachReserveId == null && s.PansionReserveId == null && s.SchoolReserveId == null);
                    break;
            }
            if (!string.IsNullOrEmpty(baseSearchDto.Q))
            {
                model = model.Where(s => s.UserPet.User.FirstName.Contains(baseSearchDto.Q) || s.UserPet.User.LastName.Contains(baseSearchDto.Q) || s.UserPet.User.Mobile.Contains(baseSearchDto.Q));
            }
            switch (baseSearchDto.SortBy)
            {
                case SortEnum.New:
                    {
                        model = model.OrderByDescending(s => s.Id);
                        break;
                    }
                case SortEnum.Old:
                    {
                        model = model.OrderBy(s => s.Id);
                        break;
                    }
                default:
                    break;
            }
            return new TripSearchDto(baseSearchDto, model, mapper);
        }

        public override async Task<BaseResultDto<TripDto>> InsertAsyncDto(TripDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<TripDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                {
                    return modelCheker;
                }
                else
                {
                    if (dto.Origin == null)
                    {
                        return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseSetOrigin, dto);
                    }
                    if (dto.Destination == null)
                    {
                        return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseSetDestination, dto);
                    }
                    var item = mapper.Map<Trip>(dto);

                    if (!item.TripStartDateTime.HasValue)
                    {
                        item.TripStartDateTime = item.CreateDate;
                    }
                    item.CreateDate = DateTime.Now;
                    item.ManualPayDate = null;
                    item.DriverStatusId = (long)DriverStatusEnum.DriverStatus_Requested;
                    item.TripStatusId = (long)TripStatusEnum.TripStatus_Requested;
                    ApplyTripPets(item, dto.UserPetIds, dto.UserPetId);
                    await _context.Trips.AddAsync(item);
                    await _context.SaveChangesAsync();
                    await Application.Services.Setting.SmsSrv.AdminRegistrationSms.QueueTripAsync(_context, _logger, item.Id);
                    var driver = await _context.Drivers.FindAsync(item.DriverId);
                    var userPet = await _context.UserPets.Include(s => s.Pet).FirstOrDefaultAsync(s => s.Id == item.UserPetId);
                    await _messageSender.SendMessageAsync(messageType: MessageTypeEnum.DriverRequest, mobileReceptor: driver.Phone, emailReceptor: null, token1: userPet.Pet.Name);
                    await _noticeService.CreateAsync(new NoticeCreateDto { Label = NoticeTypeLabels.TripDriverRequested, ActorUserId = item.UserId, ReferenceType = "Trip", ReferenceId = item.Id, DeduplicationKey = $"{NoticeTypeLabels.TripDriverRequested}:{item.Id}" });
                    return new BaseResultDto<TripDto>(true, mapper.Map<TripDto>(item));
                }

            }
            catch (Exception ex)
            {
                return new BaseResultDto<TripDto>(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex), data: dto);
            }
        }

        //public async Task<BaseResultDto<TripVDto>> InsertVDtoAsync(TripVDto vDto)
        //{
        //    var dto = mapper.Map<TripDto>(vDto);
        //    dto.TripStartDateTime = null;
        //    var item = await InsertAsyncDto(dto);
        //    if (item.IsSuccess)
        //        return await FindAsyncVDto(item.Data.Id);
        //    else
        //        return new BaseResultDto<TripVDto>(false, null);

        //}
        //public async Task ChangeTripStatusAsync(long id, TripStatusEnum status)
        //{
        //    var item = await _context.Trips.FindAsync(id);
        //    if (item != null)
        //    {

        //    }
        //}
        //public async Task ChangeTripConnectionIdAsync(TripVDto trip)
        //{
        //    var item = await _context.Trips.FindAsync(trip.Id);
        //    if (item != null)
        //    {
        //        item.ConnectionId = trip.ConnectionId;
        //        _context.Trips.Update(item);
        //        await _context.SaveChangesAsync();
        //    }
        //}
        //public async Task ChangeTripTokenAsync(TripVDto trip)
        //{
        //    var item = await _context.Trips.FindAsync(trip.Id);
        //    if (item != null)
        //    {
        //        item.UserToken = trip.UserToken;
        //        _context.Trips.Update(item);
        //        await _context.SaveChangesAsync();
        //    }
        //}
        public async Task<BaseResultDto> InsertOrUpdateAsync(TripDto dto)
        {
            Trip trip;

            if (dto.Origin == null)
            {
                return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseSetOrigin, dto);
            }

            if (dto.Destination == null)
            {
                return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseSetDestination, dto);
            }

            bool isUpdate = dto.Id > 0;

            if (isUpdate)
            {
                trip = await _context.Trips
                    .Include(s => s.TripOptions)
                    .Include(s => s.TripPets)
                    .FirstOrDefaultAsync(s => s.Id == dto.Id);

                if (trip == null || trip.TripStatusId != (long)TripStatusEnum.TripStatus_Requested)
                {
                    return new BaseResultDto(false);
                }

                mapper.Map(dto, trip);
                trip.TripOptions.Clear();
            }
            else
            {
                if (dto.IsOnline)
                {
                    var hasActiveOnlineTrip = await _context.Trips.AnyAsync(TripCurrentForUser(dto.UserId, DateTime.Now));
                    if (hasActiveOnlineTrip)
                    {
                        return new BaseResultDto<TripDto>(false, Resource.Notification.YouAlreadyHaveOnlineTrip, dto);
                    }
                    dto.DriverId = null;
                }
                else
                {
                    if (dto.DriverId == null)
                    {
                        return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseEnterTheDriver, dto);
                    }
                }
                trip = mapper.Map<Trip>(dto);
                trip.CreateDate = DateTime.Now;
            }

            if (!trip.TripStartDateTime.HasValue)
            {
                trip.IsOnline = true;
                trip.TripStartDateTime = DateTime.Now;
            }
            else
            {
                trip.IsOnline = false;
            }

            try
            {
                trip.Price = await _priceCalculationService.CalculateTripPrice(dto);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Trip price calculation failed before trip creation for user {UserId}.", dto.UserId);
                return new BaseResultDto<TripDto>(false, Resource.Notification.TripPriceCalculationFailed, dto);
            }
            trip.DriverStatusId = (long)DriverStatusEnum.DriverStatus_Requested;
            trip.TripStatusId = (long)TripStatusEnum.TripStatus_Requested;
            trip.ManualPayDate = null;
            trip.RebateId = null;
            trip.RebatePrice = 0;
            trip.PaymentPrice = trip.Price;

            if (dto.TripOptionIds != null && dto.TripOptionIds.Any())
            {
                trip.TripOptions = dto.TripOptionIds
                    .Select(id => new TripOption { Id = id })
                    .ToList();

                foreach (var option in trip.TripOptions)
                {
                    _context.Entry(option).State = EntityState.Unchanged;
                }
            }

            ApplyTripPets(trip, dto.UserPetIds, dto.UserPetId);

            if (isUpdate)
                _context.Trips.Update(trip);
            else
                await _context.Trips.AddAsync(trip);

            await _context.SaveChangesAsync();
            trip = await _context.Trips.Include(t => t.Driver).ThenInclude(t => t.ProfilePicture)
                                       .Include(t => t.Driver).ThenInclude(t => t.CertificatePicture)
                                       .Include(t => t.Driver).ThenInclude(t => t.VehicleCardPicture)
                                       .Include(t => t.UserPet).Include(t => t.DriverStatus)
                                       .Include(t => t.TripStatus).Include(t => t.TripStop).Include(t => t.TripOptions).FirstOrDefaultAsync(t => t.Id == trip.Id);

            if (!isUpdate)
                await Application.Services.Setting.SmsSrv.AdminRegistrationSms.QueueTripAsync(_context, _logger, trip.Id);

            if (!isUpdate && trip.IsOnline)
            {
                if (dto.PreviousTripId.HasValue)
                {
                    await CarryForwardDriverExclusionsAsync(dto.PreviousTripId.Value, trip.Id, trip.UserId);
                }

                await BroadcastTripAvailableAsync(trip.Id);

                await _noticeService.CreateAsync(new NoticeCreateDto
                {
                    Label = NoticeTypeLabels.TripDriverRequested,
                    ActorUserId = trip.UserId,
                    ReferenceType = "Trip",
                    ReferenceId = trip.Id,
                    DeduplicationKey = $"{NoticeTypeLabels.TripDriverRequested}:{trip.Id}"
                });
            }

            return new BaseResultDto<TripDto>(true, mapper.Map<TripDto>(trip));
        }

        public async Task<BaseResultDto<TripVDto>> GetUserCurrentTrip(long userId)
        {
            var item = await _context.Trips.Include(s => s.TripStop).Include(s => s.TripOptions).Include(s => s.UserPet).ThenInclude(s => s.User)
                .Include(s => s.DriverStatus).Include(s => s.TripStatus)
                .Include(s => s.Driver).ThenInclude(t => t.ProfilePicture)
                .Include(s => s.Driver).ThenInclude(t => t.CertificatePicture)
                .Include(s => s.Driver).ThenInclude(t => t.VehicleCardPicture)
                .Where(TripCurrentForUser(userId, DateTime.Now))
                .OrderByDescending(s => s.IsOnline)
                .ThenBy(s => s.TripStartDateTime)
                .FirstOrDefaultAsync();
            if (item != null)
            {
                return new BaseResultDto<TripVDto>(true, mapper.Map<TripVDto>(item));
            }
            return new BaseResultDto<TripVDto>(false, mapper.Map<TripVDto>(item));
        }

        // «سفر جاری» کاربر = سفر تمام‌نشده (درخواست‌شده یا پذیرفته‌شده) که مانع ثبت یک سفر جدید می‌شود.
        // سه دسته‌ی متفاوت، سه قاعده‌ی متفاوت:
        //  ۱) رزرو (متصل به رزرو کلینیک/پانسیون/مدرسه، یا سفر تاریخ‌دار مستقل CreateScheduledTripAsync):
        //     همیشه مسدودکننده است، فارغ از اینکه چقدر تا زمان حرکتش مانده — کاربر تا وقتی این رزرو باز
        //     است، حق ثبت سفر دیگری را ندارد.
        //  ۲) سرویس هفتگی پت‌رسان: فقط وقتی واقعاً «در حال انجام» است (راننده پت را تحویل گرفته،
        //     ProgressStageId >= PetPickedUp) مسدودکننده است. صرفِ داشتن سرویسِ فعال یا حتی سفرِ فردای
        //     سرویس که هنوز پذیرفته/شروع نشده، کاربر را از گرفتن سفر فوری منع نمی‌کند.
        //  ۳) سفر فوری معمولی (بدون هیچ اتصالی): طبق رفتار قبلی - بدون TripStartDateTime، یا کمتر از ۳
        //     ساعت تا حرکتش مانده.
        private static System.Linq.Expressions.Expression<Func<Trip, bool>> TripCurrentForUser(long userId, DateTime now)
        {
            var requested = (long)TripStatusEnum.TripStatus_Requested;
            var accepted = (long)TripStatusEnum.TripStatus_Accepted;
            var soon = now.AddHours(3);
            var petPickedUp = (int)TripProgressStageEnum.PetPickedUp;
            return s => s.UserId == userId
                && (s.TripStatusId == requested || s.TripStatusId == accepted)
                && (!s.PaidWithReserve || s.IsPaid)
                && (
                    s.ClinicReserveId != null || s.GroomerReserveId != null || s.CoachReserveId != null || s.PansionReserveId != null || s.SchoolReserveId != null
                    || (s.ScheduledDepartureAt != null && s.PetResanServiceScheduleId == null)
                    || (s.PetResanServiceScheduleId != null && s.ProgressStageId >= petPickedUp)
                    || ((s.ClinicReserveId == null && s.GroomerReserveId == null && s.CoachReserveId == null && s.PansionReserveId == null && s.SchoolReserveId == null
                         && s.PetResanServiceScheduleId == null && s.ScheduledDepartureAt == null)
                        && (s.TripStartDateTime == null || s.TripStartDateTime <= soon))
                );
        }

        // راننده‌ای که یک سفر رزروشده/سرویسِ پذیرفته‌شده دارد که کمتر از ۱ ساعت تا زمان حرکتش مانده، «مشغول»
        // حساب می‌شود: نه چیز جدیدی می‌تواند Accept کند، نه در لیست TripAvailable چیزی می‌بیند — تا برای آن سفر
        // آماده بماند. excludeTripId برای وقتی است که خودِ همین سفر در حال Accept شدن است (نباید خودش را
        // مسدودکننده‌ی خودش حساب کند).
        private async Task<bool> DriverIsInUpcomingBusyWindowAsync(long driverId, long? excludeTripId = null)
        {
            var accepted = (long)TripStatusEnum.TripStatus_Accepted;
            var busyThreshold = DateTime.Now.AddHours(1);
            return await _context.Trips.AnyAsync(t =>
                t.DriverId == driverId
                && (!excludeTripId.HasValue || t.Id != excludeTripId.Value)
                && t.TripStatusId == accepted
                && t.TripStartDateTime.HasValue
                && t.TripStartDateTime <= busyThreshold);
        }

        /// <summary>جزئیات یک سفر برای راننده‌ی همان سفر؛ شامل برنامه‌ی هفتگی اگر نوبتِ سرویس باشد.</summary>
        public async Task<BaseResultDto<TripVDto>> GetTripForDriverAsync(long id, long driverId)
        {
            var result = await FindAsyncVDto(id);
            if (!result.IsSuccess || result.Data == null || result.Data.DriverId != driverId)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.AccessDenied, null);
            return result;
        }

        // برنامه‌ی هفتگیِ سرویس را روی نوبت‌های سرویس می‌گذارد (برای اپ راننده؛ بدون قیمت/اطلاعات شخصی)
        private async Task AttachServiceInfoAsync(IEnumerable<TripVDto> trips)
        {
            var list = trips?.Where(t => t != null && t.PetResanServiceScheduleId.HasValue).ToList();
            if (list == null || list.Count == 0)
                return;

            var scheduleIds = list.Select(t => t.PetResanServiceScheduleId.Value).Distinct().ToList();
            var rows = await _context.PetResanServiceSchedules.AsNoTracking()
                .Where(s => scheduleIds.Contains(s.Id))
                .Select(s => new
                {
                    ScheduleId = s.Id,
                    Service = s.PetResanService,
                    Schedules = s.PetResanService.Schedules
                        .Where(x => x.Active)
                        .Select(x => new TripServiceScheduleVDto
                        {
                            WeekDayId = x.WeekDayId,
                            WeekDayName = x.WeekDay.Name,
                            WeekDayNumber = x.WeekDay.Number,
                            Time = x.Time,
                            ReturnTime = x.ReturnTime
                        }).ToList()
                })
                .ToListAsync();

            var byId = rows.ToDictionary(r => r.ScheduleId);
            foreach (var trip in list)
            {
                if (!byId.TryGetValue(trip.PetResanServiceScheduleId.Value, out var row))
                    continue;
                trip.PetResanService = new TripServiceInfoVDto
                {
                    ServiceId = row.Service.Id,
                    ScheduleId = row.ScheduleId,
                    Active = row.Service.Active,
                    StartDate = row.Service.StartDate,
                    TotalWeeks = row.Service.TotalWeeks,
                    EndDate = row.Service.EndDate,
                    Schedules = row.Schedules.OrderBy(x => x.WeekDayNumber).ThenBy(x => x.Time, StringComparer.Ordinal).ToList()
                };
            }
        }

        public async Task<BaseResultDto<TripVDto>> GetDriverCurrentTrip(long driverId)
        {
            var now = DateTime.Now;
            var item = await _context.Trips.Include(s => s.TripStop).Include(s => s.TripOptions).Include(s => s.UserPet).ThenInclude(s => s.User)
                .Include(s => s.DriverStatus).Include(s => s.TripStatus).Include(s => s.Driver).ThenInclude(t => t.ProfilePicture)
                .Where(s => !s.RoundTrip || !s.IsReturnLeg || !s.ScheduledDepartureAt.HasValue || s.ScheduledDepartureAt <= now)
                .Where(s => s.DriverId == driverId && s.IsOnline && (s.TripStatusId == (long)TripStatusEnum.TripStatus_Requested || s.TripStatusId == (long)TripStatusEnum.TripStatus_Accepted) && s.DriverStatusId != (long)DriverRequestStatusEnum.DriverRequestStatus_Rejected)
                .OrderBy(s => s.TripStartDateTime.HasValue && s.TripStartDateTime > now)
                .ThenBy(s => s.TripStartDateTime)
                .ThenBy(s => s.Id)
                .FirstOrDefaultAsync();
            if (item != null)
            {
                var current = mapper.Map<TripVDto>(item);
                await AttachServiceInfoAsync(new[] { current });
                return new BaseResultDto<TripVDto>(true, current);
            }
            return new BaseResultDto<TripVDto>(false, mapper.Map<TripVDto>(item));
        }

        public async Task<BaseResultDto> TripPaymentCallback(long? tripId, bool fromWallet = false)
        {
            try
            {
                var trip = await _context.Trips.Include(s => s.UserPet).AsTracking().FirstOrDefaultAsync(s => s.Id == tripId);
                if (trip == null)
                    return new BaseResultDto(false, Resource.Notification.NothingFound);
                if (trip.IsPaid)
                    return new BaseResultDto(true);

                if (fromWallet && trip.FromWallet && trip.WalletPrice > 0)
                {
                    var walletItem = new WalletDto() { Painding = false, Amount = trip.WalletPrice, UserId = trip.UserPet.UserId, TripId = trip.Id };
                    var walletResult = await _walletService.InsertUpdateTripAsync(walletItem, true);
                    if (!walletResult.IsSuccess)
                        return new BaseResultDto(false);
                }
                trip.IsPaid = true;
                _context.Trips.Update(trip);
                await _context.SaveChangesAsync();
                _rebateService.IncreaseUseCount(trip);
                return new BaseResultDto(true, Resource.Notification.Success);
            }
            catch (Exception)
            {
                return new BaseResultDto(false);

            }
        }

        public async Task<BaseResultDto<ManualPayTripDto>> ManualTripPaymentAsync(ManualPayTripDto dto)
        {
            var trip = await _context.Trips.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id);

            trip.IsPaid = true;
            trip.ManualPayDate = DateTime.Now;

            _context.Trips.Update(trip);
            await _context.SaveChangesAsync();
            return new BaseResultDto<ManualPayTripDto>(true, Resource.Notification.Success, dto);

        }

        public async Task<BaseResultDto<TripDriverChangeStatusDto>> UpdateTripDriverStatusAsync(TripDriverChangeStatusDto dto)
        {
            var trip = await _context.Trips.AsNoTracking().FirstOrDefaultAsync(s => s.Id == dto.Id);

            if (trip == null)
            {
                return new BaseResultDto<TripDriverChangeStatusDto>(false, Resource.Notification.NothingFound, dto);
            }

            if (trip.DriverId.HasValue && trip.DriverId != dto.DriverId)
            {
                return new BaseResultDto<TripDriverChangeStatusDto>(false, Resource.Notification.ThisTripHasBeenReservedForAnotherDriver, dto);
            }

            var driver = await _context.Drivers.FirstOrDefaultAsync(s => s.Id == dto.DriverId);
            var userPet = await _context.UserPets
                .Include(s => s.Pet)
                .Include(s => s.User)
                .FirstOrDefaultAsync(s => s.Id == trip.UserPetId);

            if (dto.DriverStatusId == (long)DriverStatusEnum.DriverStatus_Accepted)
            {
                if (driver.OnlineExpiresAtUtc.HasValue && driver.OnlineExpiresAtUtc.Value <= DateTime.UtcNow)
                    return new BaseResultDto<TripDriverChangeStatusDto>(false, "برای دریافت سفر دوباره آنلاین شوید.", dto);
                // راننده‌ای که یک سفر رزروشده/سرویسِ پذیرفته‌شده‌ی دیگر دارد و کمتر از ۱ ساعت تا حرکتش مانده،
                // نمی‌تواند چیز جدیدی Accept کند — باید برای همان سفر آماده بماند.
                if (await DriverIsInUpcomingBusyWindowAsync(dto.DriverId, dto.Id))
                {
                    return new BaseResultDto<TripDriverChangeStatusDto>(false, Resource.Notification.DriverHasUpcomingScheduledTrip, dto);
                }

                // آپدیت اتمیک با شرط DriverId == null در همون UPDATE — جلوگیری از race condition
                // وقتی چند راننده هم‌زمان می‌زنن قبول؛ فقط اولی که واقعاً commit بشه برنده‌ست.
                // راننده‌ای که قبلاً این سفر (یا نسخه‌ی قبلی‌اش) را رد/لغو کرده، دیگر نمی‌تواند آن را بپذیرد.
                var claimedRows = await _context.Trips
                    .Where(t => t.Id == dto.Id
                        && t.DriverId == null
                        && (!t.PaidWithReserve || t.IsPaid)
                        && t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested
                        && !_context.TripDriverExclusions.Any(e => e.TripId == t.Id && e.DriverId == dto.DriverId))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(t => t.DriverId, dto.DriverId)
                        .SetProperty(t => t.DriverStatusId, dto.DriverStatusId)
                        .SetProperty(t => t.TripStatusId, (long)TripStatusEnum.TripStatus_Accepted)
                        .SetProperty(t => t.ProgressStageId, (int)TripProgressStageEnum.EnRouteOrigin)
                        .SetProperty(t => t.ProgressUpdateDate, DateTime.Now));

                if (claimedRows == 0)
                {
                    return new BaseResultDto<TripDriverChangeStatusDto>(false, Resource.Notification.ThisTripHasBeenReservedForAnotherDriver, dto);
                }

                await _messageSender.SendMessageAsync(
                    messageType: MessageTypeEnum.DriverAccepted,
                    mobileReceptor: userPet.User.Mobile,
                    emailReceptor: null,
                    token1: driver.Name,
                    token2: userPet.Name,
                    sendDate: DateTime.Now
                    );
            }
            else if (dto.DriverStatusId == (long)DriverStatusEnum.DriverStatus_Rejected)
            {
                // این سفر همچنان بدون‌راننده باقی می‌ماند و برای بقیه‌ی راننده‌ها نمایش داده می‌شود — فقط
                // برای همین راننده (به‌صورت جداگانه، نه یک فیلد مشترک روی خود سفر) دیگر نمایش داده نمی‌شود.
                var stillOpen = await _context.Trips.AnyAsync(t => t.Id == dto.Id
                    && t.DriverId == null
                    && t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested);

                if (!stillOpen)
                {
                    return new BaseResultDto<TripDriverChangeStatusDto>(false, Resource.Notification.ThisTripHasBeenReservedForAnotherDriver, dto);
                }

                var alreadyExcluded = await _context.TripDriverExclusions
                    .AnyAsync(e => e.TripId == dto.Id && e.DriverId == dto.DriverId);

                if (!alreadyExcluded)
                {
                    await _context.TripDriverExclusions.AddAsync(new TripDriverExclusion
                    {
                        TripId = dto.Id,
                        DriverId = dto.DriverId,
                        ReasonId = (int)TripDriverExclusionReasonEnum.Rejected,
                        CreateDate = DateTime.Now
                    });
                    await _context.SaveChangesAsync();

                    await _noticeService.CreateAsync(new NoticeCreateDto { Label = NoticeTypeLabels.TripDriverSelectionRequired, ReferenceType = "Trip", ReferenceId = trip.Id, DeduplicationKey = $"{NoticeTypeLabels.TripDriverSelectionRequired}:{trip.Id}:{dto.DriverId}" });
                }
            }
            else
            {
                return new BaseResultDto<TripDriverChangeStatusDto>(false, Resource.Notification.PleaseChangeTheStatus, dto);
            }

            return new BaseResultDto<TripDriverChangeStatusDto>(true, Resource.Notification.Success, dto);
        }

        public async Task<BaseResultDto<TripUserChangeStatusDto>> UpdateTripUserStatusAsync(TripUserChangeStatusDto dto)
        {
            var trip = await _context.Trips.AsTracking()
                .FirstOrDefaultAsync(s => s.Id == dto.Id && s.UserId == _currentUser.CurrentUser.UserId);

            if (trip == null)
                return new BaseResultDto<TripUserChangeStatusDto>(false, Resource.Notification.NothingFound, dto);

            trip.TripStatusId = dto.TripStatusId;

            if (dto.TripStatusId == (long)TripStatusEnum.TripStatus_Requested || trip.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted)
            {
                return new BaseResultDto<TripUserChangeStatusDto>(false, Resource.Notification.PleaseChangeTheStatus, dto);
            }
            else if (dto.TripStatusId == (long)TripStatusEnum.TripStatus_Canceled)
            {
                // لغو سفر دیگر از این endpoint عمومی ممکن نیست — باید دلیل لغو ثبت شود (از UpdateTripUserStatusController.Put
                // به CancelByUserAsync/EndUser/TripUserCancel منتقل شده).
                return new BaseResultDto<TripUserChangeStatusDto>(false, Resource.Notification.PleaseChangeTheStatus, dto);
            }
            else
            {
                trip.TripStatusId = (long)TripStatusEnum.TripStatus_Accepted;
                var user = await _context.Users.FirstOrDefaultAsync(s => s.Id == trip.UserId);

                if (!trip.IsOnline)
                {
                    var allDrivers = await _context.Drivers.Where(s => s.Deleted == false && s.Active).ToListAsync();
                    foreach (var d in allDrivers)
                    {
                        await _messageSender.SendMessageAsync(messageType: MessageTypeEnum.RequestAllDrivers, mobileReceptor: d.Phone, emailReceptor: null, token1: trip.TripStartDateTime?.ToJalaliDate(), token2: trip.TripStartDateTime.Value.ToString("HH:mm"));
                    }
                }
                else
                {

                    await _noticeService.CreateAsync(new NoticeCreateDto { Label = NoticeTypeLabels.TripDriverRequested, ActorUserId = trip.UserId, ReferenceType = "Trip", ReferenceId = trip.Id, DeduplicationKey = $"{NoticeTypeLabels.TripDriverRequested}:{trip.Id}" });
                }
            }

            _context.Trips.Update(trip);
            await _context.SaveChangesAsync();
            return new BaseResultDto<TripUserChangeStatusDto>(true, Resource.Notification.Success, dto);
        }

        /// <summary>
        /// انتخاب دستی راننده توسط ادمین — فقط برای سفرهایی که هنوز هیچ راننده‌ای قبول نکرده (معمولاً
        /// سفرهای رزرویی که تا نزدیکی موعد، کسی از راننده‌ها Broadcast رو قبول نکرده). دقیقاً همون اثر
        /// «راننده قبول کرد» رو داره — سفر مستقیم می‌ره روی Accepted، نه یک وضعیت میانی جدید.
        /// </summary>
        public async Task<BaseResultDto<TripAdminChooseDriverDto>> ChooseDriverAsync(TripAdminChooseDriverDto dto)
        {
            var trip = await _context.Trips.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id);
            if (trip == null)
                return new BaseResultDto<TripAdminChooseDriverDto>(false, Resource.Notification.NothingFound, dto);

            if (trip.DriverId.HasValue || trip.TripStatusId != (long)TripStatusEnum.TripStatus_Requested)
                return new BaseResultDto<TripAdminChooseDriverDto>(false, Resource.Notification.ThisTripHasBeenReservedForAnotherDriver, dto);

            // سفرِ همراه رزرو تا وقتی رزرو پرداخت نشده راننده نمی‌گیرد.
            if (trip.PaidWithReserve && !trip.IsPaid)
                return new BaseResultDto<TripAdminChooseDriverDto>(false, Resource.Notification.TripPaidWithReserve, dto);

            var driver = await _context.Drivers.FirstOrDefaultAsync(s => s.Id == dto.DriverId && !s.Deleted);
            if (driver == null || !driver.Active || driver.StatusId != (long)DriverRequestStatusEnum.DriverRequestStatus_Accepted)
                return new BaseResultDto<TripAdminChooseDriverDto>(false, Resource.Notification.DriverRequesterUserInvalid, dto);

            if (await DriverIsInUpcomingBusyWindowAsync(dto.DriverId, dto.Id))
                return new BaseResultDto<TripAdminChooseDriverDto>(false, Resource.Notification.DriverHasUpcomingScheduledTrip, dto);

            var userPet = await _context.UserPets.Include(s => s.Pet).FirstOrDefaultAsync(s => s.Id == trip.UserPetId);

            trip.DriverId = dto.DriverId;
            trip.DriverStatusId = (long)DriverStatusEnum.DriverStatus_Accepted;
            trip.TripStatusId = (long)TripStatusEnum.TripStatus_Accepted;
            trip.ProgressStageId = (int)TripProgressStageEnum.EnRouteOrigin;
            trip.ProgressUpdateDate = DateTime.Now;

            _context.Trips.Update(trip);
            await _context.SaveChangesAsync();

            try
            {
                await _messageSender.SendMessageAsync(messageType: MessageTypeEnum.UserChooseDriver, mobileReceptor: driver.Phone, emailReceptor: null, token1: userPet?.Pet?.Name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Notifying driver {DriverId} for admin-assigned trip {TripId} failed.", driver.Id, trip.Id);
            }

            try
            {
                await _pushNotificationService.SendPushAsync(PushTypeEnum.PushTripRequestAvailable, driver.OwnerId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Sending admin-assignment push for trip {TripId} failed.", trip.Id);
            }

            return new BaseResultDto<TripAdminChooseDriverDto>(true, Resource.Notification.Success, dto);
        }

        /// <summary>
        /// تغییر وضعیت دستی سفر توسط ادمین. لغو و تکمیل به AdminCancelAsync / AdminCompleteAsync هدایت می‌شوند (اعلان و
        /// فیلدهای لغو دارند)؛ اینجا فقط «برگرداندن» سفر به درخواست‌شده یا پذیرفته‌شده مجاز است:
        ///  - درخواست‌شده: راننده‌ی سفر آزاد می‌شود و سفر دوباره برای رانندگان نمایش داده می‌شود؛
        ///  - پذیرفته‌شده: فقط وقتی سفر راننده دارد.
        /// </summary>
        public async Task<BaseResultDto<TripChangeStatusDto>> TripChangeStatusAsync(TripChangeStatusDto dto)
        {
            var trip = await _context.Trips.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id);
            if (trip == null)
                return new BaseResultDto<TripChangeStatusDto>(false, Resource.Notification.NothingFound, dto);

            if (dto.TripStatusId == (long)TripStatusEnum.TripStatus_Canceled)
            {
                var cancelResult = await AdminCancelAsync(new TripAdminActionDto { Id = dto.Id });
                return cancelResult.IsSuccess
                    ? new BaseResultDto<TripChangeStatusDto>(true, Resource.Notification.Success, dto)
                    : new BaseResultDto<TripChangeStatusDto>(false, Resource.Notification.PleaseChangeTheStatus, dto);
            }

            if (dto.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted)
            {
                var completeResult = await AdminCompleteAsync(new TripAdminActionDto { Id = dto.Id });
                return completeResult.IsSuccess
                    ? new BaseResultDto<TripChangeStatusDto>(true, Resource.Notification.Success, dto)
                    : new BaseResultDto<TripChangeStatusDto>(false, Resource.Notification.PleaseChangeTheStatus, dto);
            }

            if (dto.TripStatusId != (long)TripStatusEnum.TripStatus_Requested &&
                dto.TripStatusId != (long)TripStatusEnum.TripStatus_Accepted)
                return new BaseResultDto<TripChangeStatusDto>(false, Resource.Notification.InvalidData, dto);

            if (trip.TripStatusId == dto.TripStatusId)
                return new BaseResultDto<TripChangeStatusDto>(true, Resource.Notification.Success, dto);

            if (dto.TripStatusId == (long)TripStatusEnum.TripStatus_Accepted)
            {
                if (!trip.DriverId.HasValue)
                    return new BaseResultDto<TripChangeStatusDto>(false, Resource.Notification.PleaseChangeTheStatus, dto);
                trip.DriverStatusId = (long)DriverStatusEnum.DriverStatus_Accepted;
                if (trip.ProgressStageId == (int)TripProgressStageEnum.None)
                    trip.ProgressStageId = (int)TripProgressStageEnum.EnRouteOrigin;
            }
            else
            {
                // برگشت به «درخواست‌شده»: راننده آزاد و پیشرفت مسیر صفر می‌شود؛ فیلدهای لغو پاک می‌شوند.
                trip.DriverId = null;
                trip.DriverStatusId = (long)DriverStatusEnum.DriverStatus_Requested;
                trip.ProgressStageId = (int)TripProgressStageEnum.None;
                trip.CancelInitiatorId = null;
                trip.CancelReasonCodeId = null;
                trip.CancelReasonDetail = null;
            }

            trip.TripStatusId = dto.TripStatusId;
            trip.ProgressUpdateDate = DateTime.Now;
            _context.Trips.Update(trip);
            await _context.SaveChangesAsync();
            return new BaseResultDto<TripChangeStatusDto>(true, Resource.Notification.Success, dto);
        }

        /// <summary>لغو دستی سفر توسط ادمین (فقط سفر درخواست‌شده یا پذیرفته‌شده)؛ initiator پیش‌فرض Admin است — کنسل‌های
        /// خودکار (مثلاً لغو رزرویی که این سفر بهش وصل بود) System می‌فرستند تا در تاریخچه معلوم باشد دستی نبوده.</summary>
        public async Task<BaseResultDto<TripVDto>> AdminCancelAsync(TripAdminActionDto dto, TripCancelInitiatorEnum initiator = TripCancelInitiatorEnum.Admin)
        {
            var trip = await _context.Trips.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id);
            if (trip == null)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.NothingFound, null);

            if (trip.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted || trip.TripStatusId == (long)TripStatusEnum.TripStatus_Canceled)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.PleaseChangeTheStatus, null);

            await CancelTripByAdminCoreAsync(trip, initiator, dto.Detail, notifyUser: true);

            // فقط همین نوبت لغو می‌شود؛ اگر سرویس هفتگی هنوز فعال است نوبت هفته‌ی بعد ساخته می‌شود
            // (برای توقف کل سرویس: AdminCancelPetResanServiceAsync)
            if (trip.PetResanServiceScheduleId.HasValue)
                await CreateNextServiceOccurrenceAsync(trip.Id);
            return await FindAsyncVDto(trip.Id);
        }

        // لغو + برگشت پول + پوش راننده (و در صورت خواست، کاربر)؛ مشترک بین لغو یک سفر و لغو کل سرویس هفتگی
        private async Task CancelTripByAdminCoreAsync(Trip trip, TripCancelInitiatorEnum initiator, string detail, bool notifyUser)
        {
            var previousDriverId = trip.DriverId;

            trip.TripStatusId = (long)TripStatusEnum.TripStatus_Canceled;
            trip.CancelInitiatorId = (int)initiator;
            trip.CancelReasonCodeId = null;
            trip.CancelReasonDetail = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim();
            trip.ProgressUpdateDate = DateTime.Now;
            _context.Trips.Update(trip);
            await SaveCancellationWithRefundAsync(trip);

            try
            {
                if (notifyUser)
                    await _pushNotificationService.SendPushAsync(PushTypeEnum.PushTripCanceled, trip.UserId);
                if (previousDriverId.HasValue)
                {
                    var driver = await _context.Drivers.FindAsync(previousDriverId.Value);
                    if (driver != null)
                        await _pushNotificationService.SendPushAsync(PushTypeEnum.PushTripCanceled, driver.OwnerId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Sending admin-cancel push for trip {TripId} failed.", trip.Id);
            }
        }

        /// <summary>
        /// لغو کل سرویس هفتگیِ این سفر توسط ادمین: سرویس غیرفعال می‌شود (دیگر هیچ نوبتی ساخته نمی‌شود — نه با لغو/تکمیل
        /// نوبت‌ها، نه با لغو خودکار بدون راننده، نه با job شروع برنامه) و همه‌ی نوبت‌های شروع‌نشده‌اش لغو و پولشان برگردانده
        /// می‌شود. قبلاً پنل فقط «لغو سفر» داشت که همان نوبت را لغو و بلافاصله نوبت هفته‌ی بعد را می‌ساخت.
        /// </summary>
        public async Task<BaseResultDto<int>> AdminCancelPetResanServiceAsync(TripAdminActionDto dto)
        {
            var serviceId = await _context.Trips.AsNoTracking()
                .Where(t => t.Id == dto.Id && t.PetResanServiceScheduleId != null)
                .Select(t => (long?)t.PetResanServiceSchedule.PetResanServiceId)
                .FirstOrDefaultAsync();
            if (!serviceId.HasValue)
                return new BaseResultDto<int>(false, Resource.Notification.NothingFound, 0);

            var canceled = await StopPetResanServiceAsync(serviceId.Value, TripCancelInitiatorEnum.Admin, dto.Detail);
            return canceled < 0
                ? new BaseResultDto<int>(false, Resource.Notification.NothingFound, 0)
                : new BaseResultDto<int>(true, Resource.Notification.Success, canceled);
        }

        /// <summary>لغو گروهی سرویس‌های هفتگی از صفحه‌ی «سرویس‌های هفتگی» پنل؛ هر سرویس مثل لغو تکی متوقف می‌شود.</summary>
        public async Task<BaseResultDto<PetResanServiceSrv.Dto.PetResanServiceBulkCancelResultDto>> AdminCancelPetResanServicesAsync(PetResanServiceSrv.Dto.PetResanServiceBulkCancelDto dto)
        {
            var ids = (dto?.Ids ?? new List<long>()).Where(id => id > 0).Distinct().ToList();
            if (ids.Count == 0)
                return new BaseResultDto<PetResanServiceSrv.Dto.PetResanServiceBulkCancelResultDto>(false, Resource.Notification.NothingFound, null);

            var result = new PetResanServiceSrv.Dto.PetResanServiceBulkCancelResultDto();
            foreach (var id in ids)
            {
                try
                {
                    var canceled = await StopPetResanServiceAsync(id, TripCancelInitiatorEnum.Admin, dto.Detail);
                    if (canceled < 0)
                    {
                        result.NotFound++;
                        continue;
                    }
                    result.Services++;
                    result.Occurrences += canceled;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Bulk-canceling weekly service {ServiceId} failed.", id);
                }
                finally
                {
                    // هر سرویس با context تمیز؛ موجودیت‌های ردیابی‌شده‌ی سرویس قبلی نباید در ذخیره‌ی بعدی بیایند
                    (_context as DbContext)?.ChangeTracker.Clear();
                }
            }

            return new BaseResultDto<PetResanServiceSrv.Dto.PetResanServiceBulkCancelResultDto>(result.Services > 0, result.Services > 0 ? Resource.Notification.Success : Resource.Notification.NothingFound, result);
        }

        /// <summary>
        /// توقف یک سرویس هفتگی (مشترک بین لغو ادمین از سفر، لغو گروهی سرویس‌ها و توقف خودکارِ بی‌راننده): اول غیرفعال، بعد لغو
        /// همه‌ی نوبت‌های شروع‌نشده با برگشت پول و یک پوش به کاربر. خروجی: تعداد نوبت‌های لغوشده، یا -1 اگر سرویس پیدا نشد.
        /// </summary>
        private async Task<int> StopPetResanServiceAsync(long serviceId, TripCancelInitiatorEnum initiator, string detail)
        {
            var service = await _context.PetResanServices.AsTracking().FirstOrDefaultAsync(s => s.Id == serviceId);
            if (service == null)
                return -1;

            // اول غیرفعال: CreateNextServiceOccurrenceAsync و GenerateUpcomingOccurrencesAsync سرویس غیرفعال را رد می‌کنند
            if (service.Active || !service.CancelDate.HasValue)
            {
                service.Active = false;
                service.CancelDate ??= DateTime.Now;
                await _context.SaveChangesAsync();
            }

            // نوبت‌های درخواست‌شده (هر زمان) و پذیرفته‌شده‌ای که زمانشان نرسیده و راننده هنوز به مبدا نرسیده
            // (پذیرش با EnRouteOrigin ثبت می‌شود)؛ سفرِ در جریان دست نمی‌خورد
            var now = DateTime.Now;
            var tripIds = await _context.Trips.AsNoTracking()
                .Where(t => t.PetResanServiceSchedule.PetResanServiceId == service.Id
                    && (t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested
                        || (t.TripStatusId == (long)TripStatusEnum.TripStatus_Accepted
                            && t.ProgressStageId <= (int)TripProgressStageEnum.EnRouteOrigin
                            && t.TripStartDateTime > now)))
                .Select(t => t.Id)
                .ToListAsync();

            var canceled = 0;
            foreach (var tripId in tripIds)
            {
                try
                {
                    var trip = await _context.Trips.AsTracking().FirstOrDefaultAsync(t => t.Id == tripId);
                    if (trip == null
                        || trip.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted
                        || trip.TripStatusId == (long)TripStatusEnum.TripStatus_Canceled)
                        continue;
                    await CancelTripByAdminCoreAsync(trip, initiator, detail, notifyUser: false);
                    canceled++;
                }
                catch (Exception ex)
                {
                    // یک نوبت مشکل‌دار نباید بقیه را نگه دارد؛ سرویس به‌هرحال غیرفعال شده و نوبت تازه‌ای ساخته نمی‌شود
                    _logger.LogError(ex, "Canceling occurrence {TripId} of weekly service {ServiceId} failed.", tripId, service.Id);
                }
            }

            // یک پوش برای کاربر، نه یکی برای هر نوبت
            if (canceled > 0)
            {
                try
                {
                    await _pushNotificationService.SendPushAsync(PushTypeEnum.PushTripCanceled, service.UserId);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Sending weekly-service cancel push for service {ServiceId} failed.", service.Id);
                }
            }

            _logger.LogInformation("Weekly service {ServiceId} stopped by {Initiator}: {Count} upcoming occurrence(s) canceled.", service.Id, initiator, canceled);
            return canceled;
        }

        /// <summary>
        /// بعد از لغو خودکارِ بی‌راننده‌ی یک نوبت: اگر آخرین <see cref="PetResanServiceTripRules.StopAfterNoDriverDays"/> روزِ
        /// سرویس همه بدون راننده بوده‌اند، سرویس متوقف می‌شود (به‌جای ساختن نوبت هفته‌ی بعد). اگر راننده‌ای یک نوبت آینده را
        /// پذیرفته، سرویس قابل‌انجام است و متوقف نمی‌شود. true یعنی متوقف شد.
        /// </summary>
        private async Task<bool> StopServiceAfterRepeatedNoDriverAsync(long tripId)
        {
            try
            {
                var serviceId = await _context.Trips.AsNoTracking()
                    .Where(t => t.Id == tripId && t.PetResanServiceScheduleId != null)
                    .Select(t => (long?)t.PetResanServiceSchedule.PetResanServiceId)
                    .FirstOrDefaultAsync();
                if (!serviceId.HasValue)
                    return false;

                var now = DateTime.Now;
                if (await _context.Trips.AnyAsync(t => t.PetResanServiceSchedule.PetResanServiceId == serviceId.Value
                        && t.TripStatusId == (long)TripStatusEnum.TripStatus_Accepted
                        && t.TripStartDateTime > now))
                    return false;

                // نوبت‌های تمام‌شده (تکمیل/لغو)؛ لغو System در نوبت سرویس فقط از job لغو خودکارِ بی‌راننده می‌آید
                var finished = await _context.Trips.AsNoTracking()
                    .Where(t => t.PetResanServiceSchedule.PetResanServiceId == serviceId.Value
                        && t.TripStartDateTime != null
                        && (t.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted || t.TripStatusId == (long)TripStatusEnum.TripStatus_Canceled))
                    .OrderByDescending(t => t.TripStartDateTime)
                    .Take(20)
                    .Select(t => new
                    {
                        Start = t.TripStartDateTime.Value,
                        NoDriver = t.TripStatusId == (long)TripStatusEnum.TripStatus_Canceled
                            && t.CancelInitiatorId == (int)TripCancelInitiatorEnum.System
                            && t.DriverId == null
                    })
                    .ToListAsync();

                if (!PetResanServiceTripRules.ShouldStopForNoDriver(finished.Select(o => (o.Start, o.NoDriver))))
                    return false;

                var canceled = await StopPetResanServiceAsync(serviceId.Value, TripCancelInitiatorEnum.System, Resource.Notification.PetResanServiceStoppedNoDriver);
                if (canceled < 0)
                    return false;
                _logger.LogInformation("Weekly service {ServiceId} auto-stopped: no driver on {Days} consecutive service days.", serviceId.Value, PetResanServiceTripRules.StopAfterNoDriverDays);
                return true;
            }
            catch (Exception ex)
            {
                // در خطا مثل قبل نوبت هفته‌ی بعد ساخته می‌شود؛ لغو خودِ سفر نباید به‌خاطر این بررسی شکست بخورد
                _logger.LogError(ex, "Checking auto-stop for the weekly service of trip {TripId} failed.", tripId);
                return false;
            }
        }

        // لغو خودکار سفر پت‌رسانِ متصل، وقتی خودِ رزرو (خدمت/پانسیون/مدرسه) لغو می‌شود؛ بی‌صدا نادیده می‌گیرد اگر
        // سفری نبود یا قبلاً تمام/لغو شده بود — چیزی نباید لغوِ خودِ رزرو را متوقف کند.

        public Task CancelLinkedTripForClinicReserveAsync(long clinicReserveId) =>
            CancelLinkedTripAsync(t => t.ClinicReserveId == clinicReserveId);

        public Task CancelLinkedTripForPansionReserveAsync(long pansionReserveId) =>
            CancelLinkedTripAsync(t => t.PansionReserveId == pansionReserveId);

        public Task CancelLinkedTripForSchoolReserveAsync(long schoolReserveId) =>
            CancelLinkedTripAsync(t => t.SchoolReserveId == schoolReserveId);

        public Task CancelLinkedTripForGroomerReserveAsync(long groomerReserveId) =>
            CancelLinkedTripAsync(t => t.GroomerReserveId == groomerReserveId);

        public Task CancelLinkedTripForCoachReserveAsync(long coachReserveId) =>
            CancelLinkedTripAsync(t => t.CoachReserveId == coachReserveId);

        // بستن بی‌صدا (بدون پوش و برگشت پول): فقط برای سفرِ همراه رزرو که هنوز پولی برایش گرفته نشده.
        private static Task<int> SilentCancelAsync(IQueryable<Trip> trips) =>
            trips.ExecuteUpdateAsync(setters => setters
                .SetProperty(t => t.TripStatusId, (long)TripStatusEnum.TripStatus_Canceled)
                .SetProperty(t => t.CancelInitiatorId, (int?)TripCancelInitiatorEnum.System)
                .SetProperty(t => t.ProgressUpdateDate, DateTime.Now));

        /// <summary>برداشتن سفر همراهی که از مسیر قبلی در انتظار پرداخت ثبت شده است.</summary>
        public async Task<BaseResultDto> DiscardBundledTripAsync(PaymentCallbackTypeEnum type, long reserveId, long userId)
        {
            if (LinkedPetResanTripHelper.ReserveMatch(type, reserveId) == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            var pending = LinkedPetResanTripHelper.PendingBundled(_context.Trips, type, reserveId).Where(t => t.UserId == userId);
            if (type is PaymentCallbackTypeEnum.ClinicReserve or PaymentCallbackTypeEnum.CoachReserve or PaymentCallbackTypeEnum.GroomerReserve)
            {
                await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
                if (await PaymentAttemptRules.HasLiveAttemptAsync(_context, type.ToString(), reserveId.ToString()) && await pending.AnyAsync())
                    return new BaseResultDto(false, Resource.Notification.PaymentPreviousAttemptVerifying);
                await SilentCancelAsync(pending);
                await transaction.CommitAsync();
            }
            else
            {
                await SilentCancelAsync(pending);
            }
            return new BaseResultDto(true, Resource.Notification.Success);
        }

        public async Task<BaseResultDto> ConfirmBundledTripPaidAsync(PaymentCallbackTypeEnum type, long reserveId, bool fromWallet)
        {
            var trip = await LinkedPetResanTripHelper.PendingBundled(_context.Trips.AsTracking(), type, reserveId)
                .OrderByDescending(t => t.Id)
                .FirstOrDefaultAsync();
            if (trip == null)
                return new BaseResultDto(true);

            if (fromWallet && trip.FromWallet && trip.WalletPrice > 0)
            {
                var walletResult = await _walletService.InsertUpdateTripAsync(
                    new WalletDto { Painding = false, Amount = trip.WalletPrice, UserId = trip.UserId, TripId = trip.Id }, true);
                if (!walletResult.IsSuccess)
                    return new BaseResultDto(false);
            }
            trip.IsPaid = true;
            await _context.SaveChangesAsync();
            if (trip.RebateId.HasValue)
                _rebateService.IncreaseUseCount(trip);

            await AnnounceLinkedTripAsync(trip);
            return new BaseResultDto(true);
        }

        // اعلام سفر به راننده‌ها + اعلان «درخواست راننده» برای ادمین.
        private async Task AnnounceLinkedTripAsync(Trip trip)
        {
            await Application.Services.Setting.SmsSrv.AdminRegistrationSms.QueueTripAsync(_context, _logger, trip.Id);
            await BroadcastTripAvailableAsync(trip.Id);
            try
            {
                await _noticeService.CreateAsync(new NoticeCreateDto
                {
                    Label = NoticeTypeLabels.TripDriverRequested,
                    ActorUserId = trip.UserId,
                    ReferenceType = "Trip",
                    ReferenceId = trip.Id,
                    DeduplicationKey = $"{NoticeTypeLabels.TripDriverRequested}:{trip.Id}"
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Creating driver-requested notice for trip {TripId} failed.", trip.Id);
            }
        }

        private async Task CancelLinkedTripAsync(System.Linq.Expressions.Expression<Func<Trip, bool>> reserveMatch)
        {
            try
            {
                var notFinished = new[] { (long)TripStatusEnum.TripStatus_Requested, (long)TripStatusEnum.TripStatus_Accepted };
                var predicate = System.Linq.Expressions.Expression.Lambda<Func<Trip, bool>>(
                    System.Linq.Expressions.Expression.AndAlso(
                        reserveMatch.Body,
                        System.Linq.Expressions.Expression.Call(
                            System.Linq.Expressions.Expression.Constant(notFinished),
                            typeof(long[]).GetMethod("Contains", new[] { typeof(long) })!,
                            System.Linq.Expressions.Expression.Property(reserveMatch.Parameters[0], nameof(Trip.TripStatusId)))),
                    reserveMatch.Parameters);

                // لغو رزرو پس از تحویل پت به مرکز نباید مسیر برگشت را ببندد.
                var tripId = await _context.Trips.AsNoTracking().Where(predicate)
                    .Where(t => !t.RoundTrip || !t.IsReturnLeg)
                    .Select(t => (long?)t.Id).FirstOrDefaultAsync();
                if (!tripId.HasValue)
                    return;

                // سفرِ همراه رزرو که هنوز پولش گرفته نشده: بی‌صدا بسته می‌شود.
                if (await SilentCancelAsync(_context.Trips.Where(t => t.Id == tripId.Value && t.PaidWithReserve && !t.IsPaid)) > 0)
                    return;

                await AdminCancelAsync(
                    new TripAdminActionDto { Id = tripId.Value, Detail = "رزروی که این سفر پت‌رسان به آن وصل بود لغو شد." },
                    TripCancelInitiatorEnum.System);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Auto-canceling the linked pet-taxi trip after a reservation cancel failed.");
            }
        }

        /// <summary>
        /// سهم راننده را با نرخ کمیسیون محاسبه می‌کند. برای سفر رایگان، سهم راننده هزینهٔ پاستیل است.
        /// </summary>
        private async Task ApplyDriverCommissionAsync(Trip trip)
        {
            var percent = trip.DriverId.HasValue
                ? await _context.Drivers.AsNoTracking().Where(d => d.Id == trip.DriverId.Value).Select(d => d.CommissionPercent).FirstOrDefaultAsync()
                : null;
            var total = trip.PaymentPrice > 0 ? trip.PaymentPrice : trip.Price;
            var siteShare = Math.Round(total * (double)(percent ?? 0m) / 100d);
            trip.DriverShare = total - siteShare;
            trip.SiteShare = trip.PlatformFunded ? -trip.DriverShare : siteShare;
        }

        /// <summary>تکمیل دستی سفر توسط ادمین (فقط سفر پذیرفته‌شده‌ی دارای راننده).</summary>
        public async Task<BaseResultDto<TripVDto>> AdminCompleteAsync(TripAdminActionDto dto)
        {
            var trip = await _context.Trips.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id);
            if (trip == null)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.NothingFound, null);

            if (trip.TripStatusId != (long)TripStatusEnum.TripStatus_Accepted || !trip.DriverId.HasValue)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.PleaseChangeTheStatus, null);

            var now = DateTime.Now;
            if (trip.PlatformFunded && trip.RoundTrip && (!trip.IsReturnLeg || trip.ScheduledDepartureAt > now))
                return new BaseResultDto<TripVDto>(false, "سفر رفت‌وبرگشت پس از شروع مسیر برگشت قابل تکمیل است.", null);

            trip.TripStatusId = (long)TripStatusEnum.TripStatus_Compeleted;
            trip.ProgressStageId = (int)TripProgressStageEnum.ArrivedDestination;
            trip.ProgressUpdateDate = now;
            await ApplyDriverCommissionAsync(trip);
            _context.Trips.Update(trip);
            await _context.SaveChangesAsync();

            try
            {
                await _pushNotificationService.SendPushAsync(PushTypeEnum.PushTripCompleted, trip.UserId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Sending admin-complete push for trip {TripId} failed.", trip.Id);
            }

            if (trip.PetResanServiceScheduleId.HasValue)
                await CreateNextServiceOccurrenceAsync(trip.Id);
            return await FindAsyncVDto(trip.Id);
        }

        // Job هر ۲۰ دقیقه: وقتی کاربر مستقیماً یک راننده‌ی مشخص را انتخاب کرده (Trip.DriverId پر است) و
        // آن راننده بعد از ۳۰ دقیقه هنوز نه قبول کرده نه رد، به ادمین پیامک می‌دهد.
        // نسخه‌ی قبلی فیلتر وضعیت سفر نداشت و برای هر سفر قدیمی/لغوشده هم هر ۲۰ دقیقه دوباره پیامک می‌فرستاد؛
        // حالا: فقط سفرهای هنوز-درخواستی (TripStatus_Requested) و در ۲۴ ساعت اخیر، هر سفر فقط یک‌بار
        // (ردیف پیامک قبلی با همان سه توکن نشانه‌ی ارسال است — بدون نیاز به ستون جدید).
        // پیامک به ادمین حذف شد؛ job (DriverAccept) برای سازگاری با HangFire باقی مانده و فعلاً کاری انجام نمی‌دهد.
        public Task SyncDriverAcceptAsync() => Task.CompletedTask;

        // Job هر دقیقه: سفر درخواست‌شده‌ای (فوری، رزرو یا نوبت سرویس) که ۱۰ دقیقه از ثبتش گذشته و هنوز راننده‌ای قبولش
        // نکرده ⇒ اعلان پنل به ادمین (TripDriverSelectionRequired) تا دستی راننده انتخاب کند. اگر تا مهلت
        // AutoCancelUnassignedTripsAsync (پایین‌تر) رسیدگی نشود سفر لغو می‌شود (TripDriverTimeoutRules).
        // برای سفر فوری همان پوش قبلی «ادمین در جریان است» هم به کاربر می‌رود (قبلاً بعد از ۲ دقیقه).
        // Idempotent: Notice با DeduplicationKey و پوش با چک PushNotifications قبلی (Token1=TripId).
        private static readonly TimeSpan AdminNoticeLookback = TimeSpan.FromMinutes(40);

        public async Task NotifyAdminForUnassignedTripsAsync()
        {
            var now = DateTime.Now;
            var noticeThreshold = now - TripDriverTimeoutRules.AdminNoticeDelay;
            var lookback = noticeThreshold - AdminNoticeLookback;

            var pendingTrips = await _context.Trips.AsNoTracking()
                .Where(t => t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested
                    && (!t.PaidWithReserve || t.IsPaid)
                    && t.CreateDate <= noticeThreshold
                    && t.CreateDate > lookback)
                .ToListAsync();

            foreach (var trip in pendingTrips)
            {
                try
                {
                    await _noticeService.CreateAsync(new NoticeCreateDto
                    {
                        Label = NoticeTypeLabels.TripDriverSelectionRequired,
                        ActorUserId = trip.UserId,
                        ReferenceType = "Trip",
                        ReferenceId = trip.Id,
                        DeduplicationKey = $"DriverSelectionDue:{trip.Id}"
                    });

                    if (!TripDriverTimeoutRules.IsInstant(trip.ScheduledDepartureAt, trip.PetResanServiceScheduleId) || trip.DriverId.HasValue)
                        continue;

                    var tripIdToken = trip.Id.ToString();
                    var alreadyNotified = await _context.PushNotifications
                        .AnyAsync(p => p.UserId == trip.UserId
                            && p.PushPattern.PushType.Label == nameof(PushTypeEnum.PushTripNoDriverAdminNotified)
                            && p.Token1 == tripIdToken);
                    if (!alreadyNotified)
                        await _pushNotificationService.SendPushAsync(PushTypeEnum.PushTripNoDriverAdminNotified, trip.UserId, token1: tripIdToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Notifying admin about unassigned trip {TripId} failed.", trip.Id);
                }
            }
        }

        public async Task<BaseResultDto> SetRebateCodeAsyncDto(TripSetRebateCodeDto dto)
        {
            var item = await _context.Trips.AsTracking().FirstOrDefaultAsync(s =>
                s.Id == dto.Id &&
                s.UserId == _currentUser.CurrentUser.UserId &&
                !s.IsPaid &&
                s.TripStatusId == (long)TripStatusEnum.TripStatus_Accepted);

            if (item == null)
            {
                return new BaseResultDto<TripSetRebateCodeDto>(false, Resource.Notification.NothingFound, dto);
            }
            var financialLock = await GuardFinancialChangeAsync(item.Id);
            if (financialLock != null)
                return financialLock;
            if (item.Price == 0)
            {
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.FinalPriceIsNotAvailable);
            }
            if (string.IsNullOrEmpty(dto.RebateCode))
            {
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.Unsuccess);
            }
            var rebate = _rebateService.GetRebateByCodeAsync(item, dto.RebateCode);
            if (rebate.IsSuccess)
            {
                item.Rebate = null;
                item.RebateId = rebate.Data.Id;
                item.RebatePrice = rebate.Data.FinalPrice;
                item.PaymentPrice = item.Price - item.RebatePrice;
                _context.Trips.Update(item);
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
            var item = await _context.Trips.AsTracking().FirstOrDefaultAsync(s =>
                s.Id == id && s.UserId == _currentUser.CurrentUser.UserId && !s.IsPaid);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var financialLock = await GuardFinancialChangeAsync(item.Id);
            if (financialLock != null)
                return financialLock;
            item.RebateId = null;
            item.RebatePrice = 0;
            item.PaymentPrice = item.Price;
            _context.Trips.Update(item);
            await _context.SaveChangesAsync();
            return new BaseResultDto(isSuccess: true, val: Resource.Notification.Success);
        }

        public async Task<BaseResultDto> SetWalletAsyncDto(TripSetWalletDto dto)
        {
            var item = await _context.Trips.Include(s => s.UserPet).AsTracking().FirstOrDefaultAsync(s =>
                s.Id == dto.Id &&
                s.UserId == _currentUser.CurrentUser.UserId &&
                s.TripStatusId == (long)TripStatusEnum.TripStatus_Accepted);
            if (item == null)
            {
                return new BaseResultDto<TripSetWalletDto>(false, Resource.Notification.NothingFound, dto);
            }
            if (item.PlatformFunded)
                return new BaseResultDto(true, Resource.Notification.Success);

            var financialLock = await GuardFinancialChangeAsync(item.Id);
            if (financialLock != null)
                return financialLock;
            if (dto.FromWallet)
            {
                item.FromWallet = true;
                item.WalletPrice = item.PaymentPrice;
            }
            else
            {
                item.FromWallet = false;
                item.WalletPrice = 0;
            }
            _context.Trips.Update(item);
            await _context.SaveChangesAsync();
            return new BaseResultDto(isSuccess: true, val: Resource.Notification.Success);
        }

        // تغییر کیف پول/تخفیف توسط خود کاربر: تلاش درگاهِ رهاشده (برگشت بدون پرداخت / نرسیدن به درگاه) دیگر قفل نمی‌کند و
        // کنار گذاشته می‌شود؛ فقط پرداخت موفق («قبلاً پرداخت شده») یا callbackِ در حال verify جلوی تغییر مبلغ را می‌گیرد.
        private Task<BaseResultDto> GuardFinancialChangeAsync(long id)
        {
            return Application.Services.Order.PaymentSrv.PaymentAttemptRules.GuardUserRetryAsync(
                _context, PaymentCallbackTypeEnum.Trip.ToString(), id.ToString(),
                Resource.Notification.PaymentTripAlreadyPaid);
        }

        public async Task<BaseResultDto<TripShareDto>> UpdateTripShareAsync(TripShareDto dto)
        {
            var trip = await _context.Trips.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id);
            if (trip.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted)
            {
                //var sharePercent = _adminSettingHelper.SharePrice.TripDriverShare;
                var total = trip.PaymentPrice;

                //trip.DriverShare = (total * sharePercent) / 100;
                trip.SiteShare = total - trip.DriverShare;
            }
            else
            {
                return new BaseResultDto<TripShareDto>(false, Resource.Notification.TriphasNotCompletedYet, dto);
            }
            _context.Trips.Update(trip);
            await _context.SaveChangesAsync();
            return new BaseResultDto<TripShareDto>(true, Resource.Notification.Success, dto);
        }

        // ===================== پت‌رسان =====================

        private static readonly TripProgressStageEnum[] ProgressOrder =
        {
            TripProgressStageEnum.EnRouteOrigin,
            TripProgressStageEnum.ArrivedOrigin,
            TripProgressStageEnum.PetPickedUp,
            TripProgressStageEnum.ArrivedDestination
        };

        private static void ApplyTripPets(Trip trip, List<long> userPetIds, long? legacyUserPetId)
        {
            var ids = (userPetIds != null && userPetIds.Any())
                ? userPetIds.Distinct().ToList()
                : (legacyUserPetId.HasValue ? new List<long> { legacyUserPetId.Value } : new List<long>());

            trip.TripPets ??= new List<TripPet>();
            trip.TripPets.Clear();

            foreach (var petId in ids)
            {
                trip.TripPets.Add(new TripPet { UserPetId = petId });
            }

            // فیلد قدیمی UserPetId برای سازگاری با کدهای قبلی (گزارش‌گیری سریع) به‌عنوان اولین پت نگه داشته می‌شود.
            trip.UserPetId = ids.FirstOrDefault();
        }

        private void DetachTripGraph(Trip trip)
        {
            foreach (var tripPet in trip.TripPets ?? Enumerable.Empty<TripPet>())
                _context.Entry(tripPet).State = EntityState.Detached;
            _context.Entry(trip).State = EntityState.Detached;
        }

        private static bool IsUniqueConstraintViolation(DbUpdateException exception) =>
            exception.InnerException is SqlException sqlException && (sqlException.Number == 2601 || sqlException.Number == 2627);

        private async Task SendTripProgressPushAsync(TripProgressStageEnum stage, long userId, string petName)
        {
            try
            {
                var pushType = stage switch
                {
                    TripProgressStageEnum.ArrivedOrigin => PushTypeEnum.PushTripArrivedOrigin,
                    TripProgressStageEnum.PetPickedUp => PushTypeEnum.PushTripPetPickedUp,
                    TripProgressStageEnum.ArrivedDestination => PushTypeEnum.PushTripArrivedDestination,
                    _ => (PushTypeEnum?)null
                };

                if (pushType == null)
                    return;

                await _pushNotificationService.SendPushAsync(pushType.Value, userId, token1: petName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Sending trip progress push for stage {Stage} to user {UserId} failed.", stage, userId);
            }
        }

        /// <summary>
        /// وقتی کاربر بعد از لغوشدن یک سفر توسط راننده، از صفحه‌ی درخواست دوباره ثبت می‌کند (با همان یا اطلاعات
        /// ویرایش‌شده)، راننده‌ای که سفر قبلی را رد یا لغو کرده بود باید در سفر جدید هم مستثنا بماند.
        /// </summary>
        private async Task CarryForwardDriverExclusionsAsync(long previousTripId, long newTripId, long userId)
        {
            var previousTrip = await _context.Trips.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == previousTripId
                    && p.UserId == userId
                    && p.TripStatusId == (long)TripStatusEnum.TripStatus_Canceled);

            if (previousTrip == null)
                return;

            var carriedDriverIds = await _context.TripDriverExclusions
                .Where(e => e.TripId == previousTripId)
                .Select(e => e.DriverId)
                .ToListAsync();

            if (previousTrip.CancelInitiatorId == (int)TripCancelInitiatorEnum.Driver && previousTrip.DriverId.HasValue)
            {
                carriedDriverIds.Add(previousTrip.DriverId.Value);
            }

            carriedDriverIds = carriedDriverIds.Distinct().ToList();
            if (!carriedDriverIds.Any())
                return;

            foreach (var driverId in carriedDriverIds)
            {
                _context.TripDriverExclusions.Add(new TripDriverExclusion
                {
                    TripId = newTripId,
                    DriverId = driverId,
                    ReasonId = (int)TripDriverExclusionReasonEnum.CarriedFromPreviousTrip,
                    CreateDate = DateTime.Now
                });
            }

            await _context.SaveChangesAsync();
        }

        /// <summary>
        /// اعلام یک سفرِ بدون‌راننده به همه‌ی راننده‌های فعال و تاییدشده — پوش broadcast.
        /// </summary>
        private async Task BroadcastTripAvailableAsync(long tripId)
        {
            try
            {
                var excludedDriverIds = await _context.TripDriverExclusions
                    .Where(e => e.TripId == tripId)
                    .Select(e => e.DriverId)
                    .ToListAsync();

                // اگر کاربر نوع خودرو مشخص نکرده باشد (VehicleTypeId == null)، همه‌ی راننده‌ها
                // (سواری و وانت) سفر را می‌بینند - جدا کردن سواری/وانت فقط وقتی که کاربر
                // صریحاً یک نوع را درخواست کرده باشد اعمال می‌شود.
                var vehicleTypeId = await _context.Trips
                    .Where(t => t.Id == tripId)
                    .Select(t => t.VehicleTypeId)
                    .FirstOrDefaultAsync();

                var activeDriverOwnerIds = await _context.Drivers
                    .Where(d => d.Deleted == false && d.Active && d.Approved && !excludedDriverIds.Contains(d.Id)
                        && (vehicleTypeId == null || d.VehicleTypeId == vehicleTypeId))
                    .Select(d => d.OwnerId)
                    .ToListAsync();

                foreach (var ownerId in activeDriverOwnerIds)
                {
                    await _pushNotificationService.SendPushAsync(PushTypeEnum.PushTripRequestAvailable, ownerId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Broadcasting trip {TripId} availability to drivers failed.", tripId);
            }
        }

        /// <summary>
        /// همه‌ی سفرهای لحظه‌ایِ بدون‌راننده — برای مرور و پذیرفتن توسط هر راننده‌ای (اولین پذیرنده برنده است).
        /// سفرهایی که همین راننده قبلاً رد کرده یا (در نسخه‌ی قبلی‌شان) لغو کرده، نمایش داده نمی‌شوند.
        /// </summary>
        public async Task<BaseResultDto<List<TripVDto>>> GetAvailableTripsForDriverAsync(long driverId)
        {
            var onlineUntil = await _context.Drivers.AsNoTracking().Where(d => d.Id == driverId)
                .Select(d => d.OnlineExpiresAtUtc).FirstOrDefaultAsync();
            if (onlineUntil.HasValue && onlineUntil.Value <= DateTime.UtcNow)
                return new BaseResultDto<List<TripVDto>>(true, new List<TripVDto>());
            // راننده‌ای که کمتر از ۱ ساعت تا سفر رزروشده/سرویسِ پذیرفته‌شده‌اش مانده، اصلاً چیز جدیدی
            // نمی‌بیند — باید برای همان آماده بماند (سازگار با گاردِ Accept در UpdateTripDriverStatusAsync).
            if (await DriverIsInUpcomingBusyWindowAsync(driverId))
                return new BaseResultDto<List<TripVDto>>(true, new List<TripVDto>());

            // نوع خودروی همین راننده - برای فیلتر سفرهایی که کاربر صریحاً یک نوع خودرو
            // (سواری/وانت) درخواست کرده؛ سفرهای بدون نوع مشخص (VehicleTypeId == null)
            // برای همه‌ی راننده‌ها نمایش داده می‌شوند.
            var driverVehicleTypeId = await _context.Drivers
                .Where(d => d.Id == driverId)
                .Select(d => d.VehicleTypeId)
                .FirstOrDefaultAsync();

            var trips = await _context.Trips
                .Where(t => t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested
                    && t.DriverId == null
                    && t.IsOnline
                    && (!t.PaidWithReserve || t.IsPaid)
                    && (t.VehicleTypeId == null || t.VehicleTypeId == driverVehicleTypeId)
                    && !_context.TripDriverExclusions.Any(e => e.TripId == t.Id && e.DriverId == driverId))
                .Include(s => s.TripStop)
                .Include(s => s.TripOptions)
                .Include(s => s.UserPet).ThenInclude(s => s.User)
                .Include(s => s.TripPets).ThenInclude(s => s.UserPet)
                .Include(s => s.DriverStatus)
                .Include(s => s.TripStatus)
                .Include(s => s.VehicleType)
                .OrderBy(t => t.CreateDate)
                .ToListAsync();

            var result = mapper.Map<List<TripVDto>>(trips);
            await AttachServiceInfoAsync(result);
            return new BaseResultDto<List<TripVDto>>(true, result);
        }

        /// <summary>
        /// سفرهای رزروشده/سرویسِ پذیرفته‌شده‌ی همین راننده که هنوز شروع نشده‌اند — برای بخش «سفرهای پیشِ‌رو»ی
        /// اپ راننده، تا بین این کار و سفرهای فوری برنامه‌ریزی کند.
        /// </summary>
        public async Task<BaseResultDto<List<TripVDto>>> GetUpcomingTripsForDriverAsync(long driverId)
        {
            var accepted = (long)TripStatusEnum.TripStatus_Accepted;
            var now = DateTime.Now;

            var trips = await _context.Trips
                .Where(t => t.DriverId == driverId
                    && t.TripStatusId == accepted
                    && t.TripStartDateTime.HasValue
                    && t.TripStartDateTime > now)
                .Include(s => s.TripStop)
                .Include(s => s.TripOptions)
                .Include(s => s.UserPet).ThenInclude(s => s.User)
                .Include(s => s.TripPets).ThenInclude(s => s.UserPet)
                .Include(s => s.DriverStatus)
                .Include(s => s.TripStatus)
                .Include(s => s.VehicleType)
                .OrderBy(t => t.TripStartDateTime)
                .ToListAsync();

            var result = mapper.Map<List<TripVDto>>(trips);
            await AttachServiceInfoAsync(result);
            return new BaseResultDto<List<TripVDto>>(true, result);
        }

        /// <summary>
        /// Job زمان‌بندی‌شده (Hangfire، هر دقیقه): به راننده‌ای که یک سفر رزروشده/سرویسِ هفتگیِ پذیرفته‌شده دارد
        /// و کمتر از ۳۰ دقیقه تا زمان حرکتش مانده، یک‌بار پوش یادآوری می‌فرستد (DriverReminderSentDate جلوی
        /// ارسال تکراری را می‌گیرد).
        /// </summary>
        public async Task SendUpcomingTripReminderPushAsync()
        {
            var accepted = (long)TripStatusEnum.TripStatus_Accepted;
            var now = DateTime.Now;
            // نوبت‌های سرویس هفتگی ۶۰ دقیقه قبل (به راننده و کاربر)، بقیه‌ی سفرهای رزروی ۳۰ دقیقه قبل (فقط راننده)
            var serviceWindowEnd = now.AddMinutes(ServiceReminderLeadMinutes);
            var otherWindowEnd = now.AddMinutes(30);

            var due = await _context.Trips
                .Include(t => t.Driver)
                .AsTracking()
                .Where(t => t.DriverId != null
                    && t.TripStatusId == accepted
                    && t.DriverReminderSentDate == null
                    && t.TripStartDateTime.HasValue
                    && t.TripStartDateTime > now
                    && t.TripStartDateTime <= serviceWindowEnd)
                .ToListAsync();

            if (due.Count == 0)
                return;

            foreach (var trip in due)
            {
                var isService = trip.PetResanServiceScheduleId.HasValue;
                if (!isService && trip.TripStartDateTime > otherWindowEnd)
                    continue;

                if (trip.Driver != null)
                {
                    try
                    {
                        if (isService)
                        {
                            await _pushNotificationService.SendPushAsync(
                                PushTypeEnum.PushTripServiceReminderDriver,
                                trip.Driver.OwnerId,
                                token1: trip.TripStartDateTime.Value.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                                token2: trip.Id.ToString());
                        }
                        else
                        {
                            await _pushNotificationService.SendPushAsync(
                                PushTypeEnum.PushTripDriverUpcomingReminder,
                                trip.Driver.OwnerId,
                                token1: "سفر رزروشده",
                                token2: trip.Id.ToString());
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send upcoming-trip reminder push for trip {TripId}.", trip.Id);
                    }
                }

                if (isService)
                {
                    try
                    {
                        // یادآوری کاربر هم یک‌بار برای هر نوبت (بدون ستون جدید: ردیف پوش قبلی با Token2 = شناسه‌ی سفر)
                        var tripIdToken = trip.Id.ToString();
                        var alreadySent = await _context.PushNotifications.AnyAsync(p =>
                            p.UserId == trip.UserId
                            && p.PushPattern.PushType.Label == nameof(PushTypeEnum.PushTripServiceReminderUser)
                            && p.Token2 == tripIdToken);
                        if (!alreadySent)
                        {
                            await _pushNotificationService.SendPushAsync(
                                PushTypeEnum.PushTripServiceReminderUser,
                                trip.UserId,
                                token1: trip.TripStartDateTime.Value.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                                token2: tripIdToken);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send service reminder push to the user of trip {TripId}.", trip.Id);
                    }
                }

                trip.DriverReminderSentDate = now;
            }

            await _context.SaveChangesAsync();
        }

        /// <summary>
        /// لغو یک سفرِ پذیرفته‌شده توسط همون راننده — سفر «مختومه» می‌شود (دیگر بازنشانی/Broadcast مجدد نمی‌شود)
        /// و دلیل لغو ثبت می‌شود. کاربر باید از صفحه‌ی درخواست سفر، درخواست جدیدی ثبت کند؛ آن درخواست جدید
        /// دیگر برای همین راننده نمایش داده نخواهد شد. بعد از تحویل‌گرفتن پت دیگر قابل لغو نیست.
        /// </summary>
        public async Task<BaseResultDto<TripVDto>> CancelByDriverAsync(TripDriverCancelDto dto, long driverId)
        {
            var trip = await _context.Trips.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id && s.DriverId == driverId);

            if (trip == null)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.NothingFound, null);

            if (trip.TripStatusId != (long)TripStatusEnum.TripStatus_Accepted)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.PleaseChangeTheStatus, null);

            if ((trip.RoundTrip && trip.IsReturnLeg) || trip.ProgressStageId >= (int)TripProgressStageEnum.PetPickedUp)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.TripCannotBeCanceledByDriverAfterPetPickup, null);

            var reasonValid = await _context.Codes.Include(c => c.CodeGroup)
                .AnyAsync(c => c.Id == dto.CancelReasonCodeId && c.Active && c.CodeGroup.Label == TripCancelReasonCodeGroups.Driver);

            if (!reasonValid)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.PleaseChangeTheStatus, null);

            trip.TripStatusId = (long)TripStatusEnum.TripStatus_Canceled;
            trip.CancelInitiatorId = (int)TripCancelInitiatorEnum.Driver;
            trip.CancelReasonCodeId = dto.CancelReasonCodeId;
            trip.CancelReasonDetail = dto.CancelDetail;
            trip.ProgressUpdateDate = DateTime.Now;

            _context.Trips.Update(trip);

            var alreadyExcluded = await _context.TripDriverExclusions
                .AnyAsync(e => e.TripId == trip.Id && e.DriverId == driverId);

            if (!alreadyExcluded)
            {
                await _context.TripDriverExclusions.AddAsync(new TripDriverExclusion
                {
                    TripId = trip.Id,
                    DriverId = driverId,
                    ReasonId = (int)TripDriverExclusionReasonEnum.DriverCanceled,
                    CreateDate = DateTime.Now
                });
            }

            await SaveCancellationWithRefundAsync(trip);

            try
            {
                await _pushNotificationService.SendPushAsync(PushTypeEnum.PushTripDriverCanceled, trip.UserId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Sending driver-cancel push for trip {TripId} failed.", trip.Id);
            }

            await _noticeService.CreateAsync(new NoticeCreateDto
            {
                Label = NoticeTypeLabels.TripDriverCanceled,
                ActorUserId = trip.UserId,
                ReferenceType = "Trip",
                ReferenceId = trip.Id,
                DeduplicationKey = $"{NoticeTypeLabels.TripDriverCanceled}:{trip.Id}"
            });

            if (trip.PetResanServiceScheduleId.HasValue)
                await CreateNextServiceOccurrenceAsync(trip.Id);
            return await FindAsyncVDto(trip.Id);
        }

        /// <summary>
        /// لغو یک سفر توسط کاربر — سفر «مختومه» می‌شود و دلیل لغو ثبت می‌شود. اگر راننده‌ای پذیرفته بود،
        /// به او اطلاع داده می‌شود. بعد از تحویل‌گرفتن پت دیگر قابل لغو نیست.
        /// </summary>
        public async Task<BaseResultDto<TripVDto>> CancelByUserAsync(TripUserCancelDto dto, long userId)
        {
            var trip = await _context.Trips.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id && s.UserId == userId);

            if (trip == null)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.NothingFound, null);

            if (trip.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted || trip.TripStatusId == (long)TripStatusEnum.TripStatus_Canceled)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.PleaseChangeTheStatus, null);

            if ((trip.RoundTrip && trip.IsReturnLeg) || trip.ProgressStageId >= (int)TripProgressStageEnum.PetPickedUp)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.TripCannotBeCanceledAfterPetPickup, null);

            var reasonValid = await _context.Codes.Include(c => c.CodeGroup)
                .AnyAsync(c => c.Id == dto.CancelReasonCodeId && c.Active && c.CodeGroup.Label == TripCancelReasonCodeGroups.User);

            if (!reasonValid)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.PleaseChangeTheStatus, null);

            var previousDriverId = trip.DriverId;

            trip.TripStatusId = (long)TripStatusEnum.TripStatus_Canceled;
            trip.CancelInitiatorId = (int)TripCancelInitiatorEnum.User;
            trip.CancelReasonCodeId = dto.CancelReasonCodeId;
            trip.CancelReasonDetail = dto.CancelDetail;
            trip.ProgressUpdateDate = DateTime.Now;

            _context.Trips.Update(trip);
            await SaveCancellationWithRefundAsync(trip);

            if (previousDriverId.HasValue)
            {
                try
                {
                    var driver = await _context.Drivers.FindAsync(previousDriverId.Value);
                    if (driver != null)
                        await _pushNotificationService.SendPushAsync(PushTypeEnum.PushTripUserCanceled, driver.OwnerId);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Sending user-cancel push for trip {TripId} failed.", trip.Id);
                }
            }

            await _noticeService.CreateAsync(new NoticeCreateDto
            {
                Label = NoticeTypeLabels.TripCancelledByUser,
                ActorUserId = trip.UserId,
                ReferenceType = "Trip",
                ReferenceId = trip.Id,
                DeduplicationKey = $"{NoticeTypeLabels.TripCancelledByUser}:{trip.Id}"
            });

            if (trip.PetResanServiceScheduleId.HasValue)
                await CreateNextServiceOccurrenceAsync(trip.Id);
            return await FindAsyncVDto(trip.Id);
        }

        /// <summary>
        /// راننده یکی از مراحل ریز سفر را اعلام می‌کند: به مبدا رسیدم / پت را تحویل گرفتم / به مقصد رسیدم.
        /// فقط انتقال دقیقاً بعدیِ توالی مجاز پذیرفته می‌شود. برای سفر رفت‌وبرگشت، رسیدن به مقصدِ رفت
        /// به‌جای اتمام سفر، مسیر برگشت را (با مبدا/مقصد جابه‌جا‌شده) دوباره از EnRouteOrigin شروع می‌کند.
        /// </summary>
        public async Task<BaseResultDto<TripVDto>> AdvanceTripProgressAsync(long tripId, long driverId, TripProgressStageEnum targetStage)
        {
            var trip = await _context.Trips
                .Include(s => s.UserPet).ThenInclude(s => s.User)
                .Include(s => s.UserPet).ThenInclude(s => s.Pet)
                .AsTracking()
                .FirstOrDefaultAsync(s => s.Id == tripId);

            if (trip == null)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.NothingFound, null);

            if (trip.DriverId != driverId)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.AccessDenied, null);

            if (trip.TripStatusId != (long)TripStatusEnum.TripStatus_Accepted)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.TripNotInStatusToChangeStage, null);

            var now = DateTime.Now;
            if (trip.PlatformFunded && trip.RoundTrip && trip.IsReturnLeg && trip.ScheduledDepartureAt > now)
                return new BaseResultDto<TripVDto>(false, "زمان شروع مسیر برگشت هنوز نرسیده است.", null);

            var currentIndex = Array.IndexOf(ProgressOrder, (TripProgressStageEnum)trip.ProgressStageId);
            var targetIndex = Array.IndexOf(ProgressOrder, targetStage);

            if (targetIndex < 0 || targetIndex != currentIndex + 1)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.TripRequestedStageNotInAllowedSequence, null);

            trip.ProgressStageId = (int)targetStage;
            trip.ProgressUpdateDate = now;

            var isFinalArrival = true;

            if (targetStage == TripProgressStageEnum.ArrivedDestination && trip.RoundTrip && !trip.IsReturnLeg)
            {
                // سفر رفت‌وبرگشت: پایان مسیر رفت — مسیر برگشت با مبدا/مقصد جابه‌جا‌شده دوباره شروع می‌شود.
                (trip.Origin, trip.Destination) = (trip.Destination, trip.Origin);
                (trip.FromAddress, trip.ToAddress) = (trip.ToAddress, trip.FromAddress);
                trip.IsReturnLeg = true;
                trip.ProgressStageId = (int)TripProgressStageEnum.EnRouteOrigin;
                if (trip.PlatformFunded)
                {
                    var plannedDeparture = await VenueReturnDepartureAsync(trip);
                    var returnDeparture = plannedDeparture is DateTime scheduled && scheduled > now ? scheduled : now;
                    trip.ScheduledDepartureAt = returnDeparture;
                    trip.TripStartDateTime = returnDeparture;
                    trip.DriverReminderSentDate = null;
                }
                isFinalArrival = false;
            }

            // رسیدن به مقصدِ نهایی (تک‌مسیره، یا مسیر برگشتِ رفت‌وبرگشت) = پایان کار سفر: وضعیت سفر «تکمیل‌شده» می‌شود،
            // سهم راننده/سایت با کمیسیون همان راننده ثبت می‌شود و سفر از «سفر جاری» راننده و کاربر خارج می‌شود.
            // قبلاً فقط ProgressStageId عوض می‌شد و سفر برای همیشه «پذیرفته‌شده» (باز) می‌ماند مگر کلاینت جداگانه وضعیت را می‌زد.
            if (targetStage == TripProgressStageEnum.ArrivedDestination && isFinalArrival)
            {
                trip.TripStatusId = (long)TripStatusEnum.TripStatus_Compeleted;
                await ApplyDriverCommissionAsync(trip);
            }

            await _context.SaveChangesAsync();

            var petName = trip.UserPet?.Pet?.Name;
            if (targetStage != TripProgressStageEnum.ArrivedDestination || isFinalArrival)
            {
                await SendTripProgressPushAsync(targetStage, trip.UserId, petName);
            }

            if (targetStage == TripProgressStageEnum.PetPickedUp)
            {
                try
                {
                    await _noticeService.CreateAsync(new NoticeCreateDto
                    {
                        Label = NoticeTypeLabels.TripPetPickedUp,
                        ActorUserId = trip.UserId,
                        ReferenceType = "Trip",
                        ReferenceId = trip.Id,
                        DeduplicationKey = $"{NoticeTypeLabels.TripPetPickedUp}:{trip.Id}"
                    });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Creating admin notice for trip pet pickup {TripId} failed.", trip.Id);
                }
            }

            if (trip.PetResanServiceScheduleId.HasValue && trip.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted)
                await CreateNextServiceOccurrenceAsync(trip.Id);
            return await FindAsyncVDto(trip.Id);
        }

        private async Task<DateTime?> VenueReturnDepartureAsync(Trip trip)
        {
            if (trip.ClinicReserveId is long clinicReserveId)
                return await _context.ClinicReserves.Where(r => r.Id == clinicReserveId)
                    .Select(r => (DateTime?)r.EndDate).FirstOrDefaultAsync();

            if (trip.GroomerReserveId is long groomerReserveId)
                return await _context.GroomerReserves.Where(r => r.Id == groomerReserveId)
                    .Select(r => (DateTime?)r.EndDate).FirstOrDefaultAsync();

            var coachReserve = await _context.CoachReserves.Where(r => r.Id == trip.CoachReserveId)
                .Select(r => new { r.DoDate, r.EndDate, r.StayDays }).FirstOrDefaultAsync();
            if (coachReserve is { StayDays: > 0 } && coachReserve.DoDate.TimeOfDay == TimeSpan.Zero &&
                trip.ScheduledDepartureAt is DateTime outbound && trip.ScheduledLeadMinutes is int leadMinutes)
                return coachReserve.EndDate.Date.Add(outbound.AddMinutes(leadMinutes).TimeOfDay);

            return coachReserve?.EndDate;
        }

        /// <summary>
        /// موقعیت لحظه‌ای راننده + وضعیت فعلی سفر، برای کاربر — فقط وقتی سفر «پذیرفته‌شده» است پاسخ می‌دهد
        /// (خارج از یک سفر فعال، کلاینت اصلاً نباید Poll کند).
        /// </summary>
        public async Task<BaseResultDto<TripLiveDto>> GetLiveForUserAsync(long tripId, long userId)
        {
            var trip = await _context.Trips.Include(s => s.Driver).AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == tripId && s.UserId == userId);

            if (trip == null)
                return new BaseResultDto<TripLiveDto>(false, Resource.Notification.NothingFound, null);

            if (trip.TripStatusId != (long)TripStatusEnum.TripStatus_Accepted || trip.Driver == null)
                return new BaseResultDto<TripLiveDto>(false, Resource.Notification.TripIsNotCurrentlyActive, null);

            var location = await _context.UserCurrentLocations.AsNoTracking()
                .FirstOrDefaultAsync(s => s.UserId == trip.Driver.OwnerId);

            return new BaseResultDto<TripLiveDto>(true, BuildLiveDto(trip, location));
        }

        /// <summary>موقعیت لحظه‌ای کاربر + وضعیت فعلی سفر، برای راننده.</summary>
        public async Task<BaseResultDto<TripLiveDto>> GetLiveForDriverAsync(long tripId, long driverId)
        {
            var trip = await _context.Trips.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == tripId && s.DriverId == driverId);

            if (trip == null)
                return new BaseResultDto<TripLiveDto>(false, Resource.Notification.NothingFound, null);

            if (trip.TripStatusId != (long)TripStatusEnum.TripStatus_Accepted)
                return new BaseResultDto<TripLiveDto>(false, Resource.Notification.TripIsNotCurrentlyActive, null);

            var location = await _context.UserCurrentLocations.AsNoTracking()
                .FirstOrDefaultAsync(s => s.UserId == trip.UserId);

            return new BaseResultDto<TripLiveDto>(true, BuildLiveDto(trip, location));
        }

        private static TripLiveDto BuildLiveDto(Trip trip, UserCurrentLocation location)
        {
            return new TripLiveDto
            {
                TripStatusId = trip.TripStatusId,
                ProgressStageId = trip.ProgressStageId,
                IsReturnLeg = trip.IsReturnLeg,
                CounterpartLocation = location?.Location != null
                    ? new Application.Common.Dto.LocationPoint.PointDto(location.Location.X, location.Location.Y)
                    : null,
                CounterpartLocationUpdatedAt = location?.LastUpdateDate
            };
        }

        /// <summary>
        /// همه‌ی سفرهای فعال (پذیرفته‌شده) به همراه آخرین موقعیت راننده و کاربر — برای نقشه‌ی زنده‌ی ادمین.
        /// </summary>
        public async Task<BaseResultDto<List<TripAdminLiveDto>>> GetActiveTripsForAdminAsync()
        {
            var trips = await _context.Trips.AsNoTracking()
                .Include(s => s.Driver)
                .Include(s => s.User)
                .Where(s => s.TripStatusId == (long)TripStatusEnum.TripStatus_Accepted)
                .OrderByDescending(s => s.ProgressUpdateDate ?? s.CreateDate)
                .ToListAsync();

            var driverOwnerIds = trips.Where(s => s.Driver != null).Select(s => s.Driver.OwnerId).Distinct().ToList();
            var userIds = trips.Select(s => s.UserId).Distinct().ToList();
            var locationUserIds = driverOwnerIds.Concat(userIds).Distinct().ToList();

            var locations = await _context.UserCurrentLocations.AsNoTracking()
                .Where(s => locationUserIds.Contains(s.UserId))
                .ToDictionaryAsync(s => s.UserId);

            var result = trips.Select(trip =>
            {
                locations.TryGetValue(trip.Driver?.OwnerId ?? 0, out var driverLocation);
                locations.TryGetValue(trip.UserId, out var userLocation);

                return new TripAdminLiveDto
                {
                    Id = trip.Id,
                    TripStatusId = trip.TripStatusId,
                    ProgressStageId = trip.ProgressStageId,
                    IsReturnLeg = trip.IsReturnLeg,
                    FromAddress = trip.FromAddress,
                    ToAddress = trip.ToAddress,
                    Origin = trip.Origin != null ? new Application.Common.Dto.LocationPoint.PointDto(trip.Origin.X, trip.Origin.Y) : null,
                    Destination = trip.Destination != null ? new Application.Common.Dto.LocationPoint.PointDto(trip.Destination.X, trip.Destination.Y) : null,
                    DriverId = trip.DriverId,
                    DriverName = trip.Driver?.Name,
                    DriverPhone = trip.Driver?.Phone,
                    DriverLocation = driverLocation?.Location != null
                        ? new Application.Common.Dto.LocationPoint.PointDto(driverLocation.Location.X, driverLocation.Location.Y)
                        : null,
                    DriverLocationUpdatedAt = driverLocation?.LastUpdateDate,
                    UserId = trip.UserId,
                    UserName = trip.User != null ? $"{trip.User.FirstName} {trip.User.LastName}".Trim() : null,
                    UserPhone = trip.User?.Mobile,
                    UserLocation = userLocation?.Location != null
                        ? new Application.Common.Dto.LocationPoint.PointDto(userLocation.Location.X, userLocation.Location.Y)
                        : null,
                    UserLocationUpdatedAt = userLocation?.LastUpdateDate
                };
            }).ToList();

            foreach (var trip in result)
            {
                if (trip.Origin == null || trip.Destination == null)
                    continue;

                try
                {
                    trip.RouteCoordinates = await _geographyService.GetDrivingRouteAsync(trip.Origin, trip.Destination);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Fetching driving route for trip {TripId} failed.", trip.Id);
                }
            }

            return new BaseResultDto<List<TripAdminLiveDto>>(true, result);
        }

        /// <summary>
        /// ساخت سفر پت‌رسانِ متصل به یک رزرو (حالت دو). راننده در همین لحظه انتخاب نمی‌شود —
        /// DispatchScheduledTripsAsync در لحظه‌ی ScheduledDepartureAt نزدیک‌ترین راننده‌ی فعال را اختصاص می‌دهد.
        /// </summary>

        /// <summary>
        /// حالت دو — نسخه‌ی پانسیون: سفرِ پت‌رسانِ متصل به یک رزرو پانسیون، برای تحویل پت هنگام ورود
        /// به هتل/مهد. دقیقاً همون منطق CreateReservationLinkedTripAsync، فقط لنگرِ زمانی متفاوته چون
        /// PansionReserve به‌جای یک DoDate واحد، یا StartTime واقعی داره (حالت روزانه/مهدی) یا فقط
        /// FromDate بدون ساعت (حالت شبانه/اقامتی — این‌جا ساعت تحویل باید از کاربر گرفته بشه).
        /// </summary>
        public async Task<BaseResultDto<TripDto>> CreateReservationLinkedTripForPansionAsync(TripPansionReservationCreateDto dto, long userId)
        {
            if (dto.ScheduledLeadMinutes != 60 && dto.ScheduledLeadMinutes != 120)
                return new BaseResultDto<TripDto>(false, Resource.Notification.TripDriverMovementIntervalMustBe60Or120, null);

            if (dto.Origin == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseSetOrigin, null);

            if (dto.Destination == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseSetDestination, null);

            var reserve = await _context.PansionReserves.AsNoTracking()
                .Include(s => s.Pansion)
                .FirstOrDefaultAsync(s => s.Id == dto.PansionReserveId && s.BookerId == userId);

            if (reserve == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.NothingFound, null);

            // رزرو لغوشده/ردشده/منقضی سفر نمی‌گیرد. رزروِ هنوز پرداخت‌نشده مجاز است: سفر «همراه رزرو» ثبت و با همان پرداخت رزرو
            // حساب می‌شود (PaidWithReserve)؛ رزروِ پرداخت‌شده مثل قبل پرداخت جدا دارد.
            if (reserve.IsCancel ||
                reserve.OwnerDecision == (int)Application.Common.Enumerable.Code.PansionReserveOwnerDecisionEnum.Rejected ||
                reserve.OwnerDecision == (int)Application.Common.Enumerable.Code.PansionReserveOwnerDecisionEnum.Expired)
                return new BaseResultDto<TripDto>(false, Resource.Notification.PansionReserveTripNotAvailable, null);

            if (!TryGetPansionDropOffMoment(reserve, dto.DropOffTime, out var dropOffAt, out var dropOffError))
                return new BaseResultDto<TripDto>(false, dropOffError, null);

            var scheduledDepartureAt = dropOffAt.AddMinutes(-dto.ScheduledLeadMinutes);
            if (scheduledDepartureAt <= DateTime.Now)
                return new BaseResultDto<TripDto>(false, Resource.Notification.TripInsufficientTimeToAppointmentForInterval, null);

            await SilentCancelAsync(LinkedPetResanTripHelper.PendingBundled(_context.Trips, PaymentCallbackTypeEnum.PansionReserve, reserve.Id));

            var alreadyLinked = await _context.Trips.AnyAsync(s =>
                s.PansionReserveId == dto.PansionReserveId &&
                s.TripStatusId != (long)TripStatusEnum.TripStatus_Canceled);

            if (alreadyLinked)
                return new BaseResultDto<TripDto>(false, Resource.Notification.TripPetDeliveryAlreadyExistsForReserve, null);

            if (await _context.Trips.AnyAsync(TripCurrentForUser(userId, DateTime.Now)))
                return new BaseResultDto<TripDto>(false, Resource.Notification.YouAlreadyHaveOnlineTrip, null);

            var priceInput = new TripDto
            {
                Origin = dto.Origin,
                Destination = dto.Destination,
                FromAddress = dto.FromAddress,
                ToAddress = dto.ToAddress,
                TripStartDateTime = scheduledDepartureAt,
                TripOptionIds = dto.TripOptionIds
            };

            var trip = new Trip
            {
                Origin = new Point(dto.Origin.x, dto.Origin.y) { SRID = 4326 },
                Destination = new Point(dto.Destination.x, dto.Destination.y) { SRID = 4326 },
                FromAddress = dto.FromAddress,
                ToAddress = dto.ToAddress,
                UserId = userId,
                IsOnline = true,
                CreateDate = DateTime.Now,
                TripStartDateTime = scheduledDepartureAt,
                DriverStatusId = (long)DriverStatusEnum.DriverStatus_Requested,
                TripStatusId = (long)TripStatusEnum.TripStatus_Requested,
                PansionReserveId = dto.PansionReserveId,
                PaidWithReserve = !reserve.IsReserved,
                ScheduledLeadMinutes = dto.ScheduledLeadMinutes,
                ScheduledDepartureAt = scheduledDepartureAt,
                OwnerRidesAlong = dto.OwnerRidesAlong,
                ScheduledDispatched = false
            };

            try
            {
                trip.Price = await _priceCalculationService.CalculateTripPrice(priceInput);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Calculating price for Pansion reservation-linked trip (reserve {ReserveId}) failed.", dto.PansionReserveId);
                return new BaseResultDto<TripDto>(false, Resource.Notification.Unsuccess, null);
            }

            if (trip.Price <= 0)
            {
                _logger.LogError("Calculated price for Pansion reservation-linked trip (reserve {ReserveId}) was {Price} at scheduled hour {Hour} — refusing to create a free trip. Check PriceCalculation coverage for this hour.", dto.PansionReserveId, trip.Price, scheduledDepartureAt.Hour);
                return new BaseResultDto<TripDto>(false, Resource.Notification.FinalPriceIsNotAvailable, null);
            }

            trip.PaymentPrice = trip.Price;

            if (dto.TripOptionIds != null && dto.TripOptionIds.Any())
            {
                var optionIds = dto.TripOptionIds.Distinct().ToList();
                var validOptionCount = await _context.TripOptions.CountAsync(o => optionIds.Contains(o.Id) && o.Active && !o.Deleted);
                if (validOptionCount != optionIds.Count)
                    return new BaseResultDto<TripDto>(false, Resource.Notification.InvalidData, null);

                trip.TripOptions = optionIds.Select(id => new TripOption { Id = id }).ToList();
                foreach (var option in trip.TripOptions)
                    _context.Entry(option).State = EntityState.Unchanged;
            }

            ApplyTripPets(trip, dto.UserPetIds, reserve.UserPetId);

            await _context.Trips.AddAsync(trip);
            await _context.SaveChangesAsync();
            await Application.Services.Setting.SmsSrv.AdminRegistrationSms.QueueTripAsync(_context, _logger, trip.Id);

            // سفرِ همراه رزرو بعد از پرداخت رزرو به راننده‌ها اعلام می‌شود (ConfirmBundledTripPaidAsync).
            if (!trip.PaidWithReserve)
                await AnnounceLinkedTripAsync(trip);

            return new BaseResultDto<TripDto>(true, mapper.Map<TripDto>(trip));
        }

        /// <summary>
        /// لحظه‌ی تحویل پت به پانسیون: برای حالت روزانه/مهدی (IsDaycare) از StartTime واقعیِ رزرو
        /// (به‌همراه SchoolCreateDate) استفاده می‌کنیم؛ برای حالت شبانه/اقامتی، FromDate فقط تاریخ داره
        /// (همیشه با ساعت ۰۰:۰۰ ذخیره می‌شه)، پس ساعت تحویل باید از خودِ کاربر (dropOffTime, "HH:mm") گرفته بشه.
        /// </summary>
        private static bool TryGetPansionDropOffMoment(PansionReserve reserve, string dropOffTime, out DateTime dropOffAt, out string errorMessage)
        {
            dropOffAt = default;
            errorMessage = null;

            // حالت از خود رزرو خوانده می‌شود؛ یک مرکز می‌تواند هم پانسیون باشد هم مهد.
            if (reserve.SchoolCreateDate.HasValue)
            {
                if (ReservationScheduleValidator.TryGetServiceStartDateTime(reserve.SchoolCreateDate.Value, reserve.StartTime, out dropOffAt))
                    return true;

                errorMessage = Resource.Notification.NothingFound;
                return false;
            }

            if (!reserve.FromDate.HasValue)
            {
                errorMessage = Resource.Notification.NothingFound;
                return false;
            }

            if (string.IsNullOrWhiteSpace(dropOffTime) ||
                !TimeSpan.TryParseExact(dropOffTime, "hh\\:mm", System.Globalization.CultureInfo.InvariantCulture, out var parsedDropOffTime))
            {
                errorMessage = Resource.Notification.PansionDropOffTimeRequired;
                return false;
            }

            dropOffAt = reserve.FromDate.Value.Date.Add(parsedDropOffTime);
            return true;
        }

        /// <summary>
        /// حالت سه — سفرِ پت‌رسانِ «تاریخ‌دار»: نه سفر لحظه‌ای (حالت یک)، نه متصل به رزرو کلینیک (حالت دو).
        /// کاربر خودش یک تاریخ/ساعت دلخواه انتخاب می‌کنه؛ درست مثل سفر لحظه‌ای به همه‌ی راننده‌ها Broadcast
        /// می‌شه و ثبتش معطل تاییدِ هیچ راننده‌ای نمی‌مونه — فقط راننده‌ی پذیرنده باید سرِ همون زمانِ مشخص‌شده
        /// در مبدا حاضر بشه. پرداخت (طبق قرارداد مشترکِ همه‌ی حالت‌ها) فقط بعد از پذیرشِ راننده امکان‌پذیره.
        /// </summary>
        public async Task<BaseResultDto<TripDto>> CreateScheduledTripAsync(TripScheduledCreateDto dto, long userId)
        {
            if (dto.Origin == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseSetOrigin, null);

            if (dto.Destination == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseSetDestination, null);

            if (dto.ScheduledDepartureAt <= DateTime.Now)
                return new BaseResultDto<TripDto>(false, Resource.Notification.ProviderReserveCannotSelectPastTime, null);

            if (await _context.Trips.AnyAsync(TripCurrentForUser(userId, DateTime.Now)))
                return new BaseResultDto<TripDto>(false, Resource.Notification.YouAlreadyHaveOnlineTrip, null);

            var priceInput = new TripDto
            {
                Origin = dto.Origin,
                Destination = dto.Destination,
                FromAddress = dto.FromAddress,
                ToAddress = dto.ToAddress,
                TripStartDateTime = dto.ScheduledDepartureAt,
                RoundTrip = dto.RoundTrip,
                TripOptionIds = dto.TripOptionIds
            };

            var trip = new Trip
            {
                Origin = new Point(dto.Origin.x, dto.Origin.y) { SRID = 4326 },
                Destination = new Point(dto.Destination.x, dto.Destination.y) { SRID = 4326 },
                FromAddress = dto.FromAddress,
                ToAddress = dto.ToAddress,
                UserId = userId,
                IsOnline = true,
                RoundTrip = dto.RoundTrip,
                CreateDate = DateTime.Now,
                TripStartDateTime = dto.ScheduledDepartureAt,
                DriverStatusId = (long)DriverStatusEnum.DriverStatus_Requested,
                TripStatusId = (long)TripStatusEnum.TripStatus_Requested,
                ScheduledDepartureAt = dto.ScheduledDepartureAt,
                OwnerRidesAlong = dto.OwnerRidesAlong,
                ScheduledDispatched = false
            };

            try
            {
                trip.Price = await _priceCalculationService.CalculateTripPrice(priceInput);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Calculating price for scheduled trip (user {UserId}) failed.", userId);
                return new BaseResultDto<TripDto>(false, Resource.Notification.Unsuccess, null);
            }

            if (trip.Price <= 0)
            {
                _logger.LogError("Calculated price for scheduled trip (user {UserId}) was {Price} at scheduled hour {Hour} — refusing to create a free trip. Check PriceCalculation coverage for this hour.", userId, trip.Price, dto.ScheduledDepartureAt.Hour);
                return new BaseResultDto<TripDto>(false, Resource.Notification.FinalPriceIsNotAvailable, null);
            }

            trip.PaymentPrice = trip.Price;

            if (dto.TripOptionIds != null && dto.TripOptionIds.Any())
            {
                trip.TripOptions = dto.TripOptionIds
                    .Select(id => new TripOption { Id = id })
                    .ToList();

                foreach (var option in trip.TripOptions)
                {
                    _context.Entry(option).State = EntityState.Unchanged;
                }
            }

            ApplyTripPets(trip, dto.UserPetIds, null);

            await _context.Trips.AddAsync(trip);
            await _context.SaveChangesAsync();
            await Application.Services.Setting.SmsSrv.AdminRegistrationSms.QueueTripAsync(_context, _logger, trip.Id);

            await BroadcastTripAvailableAsync(trip.Id);

            await _noticeService.CreateAsync(new NoticeCreateDto
            {
                Label = NoticeTypeLabels.TripDriverRequested,
                ActorUserId = trip.UserId,
                ReferenceType = "Trip",
                ReferenceId = trip.Id,
                DeduplicationKey = $"{NoticeTypeLabels.TripDriverRequested}:{trip.Id}"
            });

            return new BaseResultDto<TripDto>(true, mapper.Map<TripDto>(trip));
        }

        /// <summary>
        /// سفرِ پت‌رسانِ متصل به یک رزرو مشخص (اگه وجود داشته باشه) — برای نمایش «فلان راننده تایید کرد»
        /// یا «هنوز کسی قبول نکرده» به کاربر توی صفحه‌ی همون رزرو.
        /// </summary>

        /// <summary>
        /// سفرِ پت‌رسانِ متصل به یک رزرو پانسیون مشخص (اگه وجود داشته باشه) — نسخه‌ی پانسیونِ
        /// GetTripForReservationAsync.
        /// </summary>
        public async Task<BaseResultDto<TripVDto>> GetTripForPansionReservationAsync(long pansionReserveId, long userId)
        {
            var trip = await _context.Trips
                .Include(s => s.Driver).ThenInclude(d => d.ProfilePicture)
                .Include(s => s.Driver).ThenInclude(d => d.CertificatePicture)
                .Include(s => s.Driver).ThenInclude(d => d.VehicleCardPicture)
                .Include(s => s.DriverStatus)
                .Include(s => s.TripStatus)
                .AsNoTracking()
                .Where(s => s.PansionReserveId == pansionReserveId && s.UserId == userId)
                .OrderByDescending(s => s.Id)
                .FirstOrDefaultAsync();

            if (trip == null)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.NothingFound, null);

            return new BaseResultDto<TripVDto>(true, mapper.Map<TripVDto>(trip));
        }

        /// <summary>
        /// سفرِ پت‌رسانِ متصل به یک رزرو کلینیک (فقط «حضوری در کلینیک»). زمان حرکت = زمان نوبت (DoDate) منهای ۶۰ یا ۱۲۰ دقیقه.
        /// درخواست مستقل پت‌رسان برای رزرو حضوریِ پرداخت‌شده.
        /// </summary>
        public async Task<BaseResultDto<TripDto>> CreateReservationLinkedTripForClinicAsync(TripClinicReservationCreateDto dto, long userId)
        {
            var invalid = ValidateLinkedTripInput(dto?.ScheduledLeadMinutes, dto?.Origin, dto?.Destination);
            if (invalid != null)
                return invalid;

            var reserve = await _context.ClinicReserves.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == dto.ClinicReserveId && s.BookerId == userId);
            if (reserve == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.NothingFound, null);
            if (reserve.IsCancel || reserve.Status == (int)Application.Services.ClinicSrvs.ClinicReserveSrv.ClinicReserveStatusEnum.Complete ||
                reserve.Mode != (int)Entities.Entities.ClinicField.ClinicServiceModeEnum.InPerson)
                return new BaseResultDto<TripDto>(false, Resource.Notification.ClinicReserveTripNotAvailable, null);
            if (!reserve.IsReserved)
                return new BaseResultDto<TripDto>(false, Resource.Notification.ClinicReserveNotPaid, null);

            var petIds = new[] { reserve.UserPetId }.Concat(dto.UserPetIds ?? new List<long>()).Distinct().ToList();
            if (await _context.UserPets.CountAsync(p => petIds.Contains(p.Id) && p.UserId == userId && !p.Deleted) != petIds.Count)
                return new BaseResultDto<TripDto>(false, Resource.Notification.InvalidData, null);

            return await CreateVenueLinkedTripAsync(
                PaymentCallbackTypeEnum.ClinicReserve, reserve.Id, userId, reserve.DoDate, petIds,
                dto.Origin, dto.Destination, dto.FromAddress, dto.ToAddress, dto.ScheduledLeadMinutes, dto.OwnerRidesAlong, dto.TripOptionIds,
                trip => trip.ClinicReserveId = reserve.Id, dto.RoundTrip);
        }

        /// <summary>سفرِ پت‌رسانِ متصل به یک رزرو کلینیک مشخص (برای نمایش وضعیت راننده به کاربر).</summary>
        public async Task<BaseResultDto<TripVDto>> GetTripForClinicReservationAsync(long clinicReserveId, long userId)
        {
            var trip = await _context.Trips
                .Include(s => s.Driver).ThenInclude(d => d.ProfilePicture)
                .Include(s => s.Driver).ThenInclude(d => d.CertificatePicture)
                .Include(s => s.Driver).ThenInclude(d => d.VehicleCardPicture)
                .Include(s => s.DriverStatus)
                .Include(s => s.TripStatus)
                .AsNoTracking()
                .Where(s => s.ClinicReserveId == clinicReserveId && s.UserId == userId)
                .OrderByDescending(s => s.Id)
                .FirstOrDefaultAsync();

            if (trip == null)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.NothingFound, null);

            return new BaseResultDto<TripVDto>(true, mapper.Map<TripVDto>(trip));
        }

        /// <summary>درخواست مستقل پت‌رسان برای نوبت پرداخت‌شدهٔ آرایشگاه.</summary>
        public async Task<BaseResultDto<TripDto>> CreateReservationLinkedTripForGroomerAsync(TripGroomerReservationCreateDto dto, long userId)
        {
            var invalid = ValidateLinkedTripInput(dto?.ScheduledLeadMinutes, dto?.Origin, dto?.Destination);
            if (invalid != null)
                return invalid;

            var reserve = await _context.GroomerReserves.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == dto.GroomerReserveId && s.BookerId == userId);
            if (reserve == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.NothingFound, null);
            if (reserve.IsCancel || reserve.Status == (int)GroomerReserveStatusEnum.Complete || reserve.IsHomeService || reserve.PickupRequested)
                return new BaseResultDto<TripDto>(false, Resource.Notification.GroomerReserveTripNotAvailable, null);
            if (!reserve.IsReserved)
                return new BaseResultDto<TripDto>(false, Resource.Notification.GroomerReserveNotPaid, null);

            return await CreateVenueLinkedTripAsync(
                PaymentCallbackTypeEnum.GroomerReserve, reserve.Id, userId, reserve.DoDate,
                new List<long> { reserve.UserPetId },
                dto.Origin, dto.Destination, dto.FromAddress, dto.ToAddress, dto.ScheduledLeadMinutes, dto.OwnerRidesAlong, dto.TripOptionIds,
                trip => trip.GroomerReserveId = reserve.Id, dto.RoundTrip);
        }

        /// <summary>
        /// سفر پت‌رسان متصل به رزرو مربی — فقط «پانسیون آموزشی در مرکز» (بردن پت تا مرکز مربی). اگر رزرو ساعت ندارد (فقط تاریخ شروع)
        /// ساعت تحویل از کاربر گرفته می‌شود (dropOffTime, "HH:mm").
        /// </summary>
        public async Task<BaseResultDto<TripDto>> CreateReservationLinkedTripForCoachAsync(TripCoachReservationCreateDto dto, long userId)
        {
            var invalid = ValidateLinkedTripInput(dto?.ScheduledLeadMinutes, dto?.Origin, dto?.Destination);
            if (invalid != null)
                return invalid;

            var reserve = await _context.CoachReserves.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == dto.CoachReserveId && s.BookerId == userId);
            if (reserve == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.NothingFound, null);
            if (reserve.IsCancel || reserve.Status == (int)Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveStatusEnum.Complete ||
                reserve.Mode != (int)Entities.Entities.CoachField.CoachServiceModeEnum.InPerson)
                return new BaseResultDto<TripDto>(false, Resource.Notification.CoachReserveTripNotAvailable, null);
            if (!reserve.IsReserved)
                return new BaseResultDto<TripDto>(false, Resource.Notification.CoachReserveNotPaid, null);

            return await CreateVenueLinkedTripAsync(
                PaymentCallbackTypeEnum.CoachReserve, reserve.Id, userId, reserve.DoDate,
                new List<long> { reserve.UserPetId },
                dto.Origin, dto.Destination, dto.FromAddress, dto.ToAddress, dto.ScheduledLeadMinutes, dto.OwnerRidesAlong, dto.TripOptionIds,
                trip => trip.CoachReserveId = reserve.Id, dto.RoundTrip, dto.DropOffTime);
        }

        public async Task<BaseResultDto<TripVDto>> GetTripForCoachReservationAsync(long coachReserveId, long userId)
        {
            var trip = await _context.Trips
                .Include(s => s.Driver).ThenInclude(d => d.ProfilePicture)
                .Include(s => s.Driver).ThenInclude(d => d.CertificatePicture)
                .Include(s => s.Driver).ThenInclude(d => d.VehicleCardPicture)
                .Include(s => s.DriverStatus)
                .Include(s => s.TripStatus)
                .AsNoTracking()
                .Where(s => s.CoachReserveId == coachReserveId && s.UserId == userId)
                .OrderByDescending(s => s.Id)
                .FirstOrDefaultAsync();
            if (trip == null)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.NothingFound, null);
            return new BaseResultDto<TripVDto>(true, mapper.Map<TripVDto>(trip));
        }

        private static BaseResultDto<TripDto> ValidateLinkedTripInput(int? leadMinutes, Application.Common.Dto.LocationPoint.PointDto origin, Application.Common.Dto.LocationPoint.PointDto destination)
        {
            if (leadMinutes != 60 && leadMinutes != 120)
                return new BaseResultDto<TripDto>(false, Resource.Notification.TripDriverMovementIntervalMustBe60Or120, null);
            if (origin == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseSetOrigin, null);
            if (destination == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseSetDestination, null);
            return null;
        }

        /// <summary>
        /// هسته‌ی مشترک سفرِ متصل به رزروِ مرکز (کلینیک/آرایشگاه/مربی). زمان حرکت راننده = زمان تحویل پت به مرکز منهای leadMinutes (۶۰ یا ۱۲۰).
        /// </summary>
        private async Task<BaseResultDto<TripDto>> CreateVenueLinkedTripAsync(
            PaymentCallbackTypeEnum type, long reserveId, long userId, DateTime appointmentAt, List<long> userPetIds,
            Application.Common.Dto.LocationPoint.PointDto origin, Application.Common.Dto.LocationPoint.PointDto destination,
            string fromAddress, string toAddress, int leadMinutes, bool ownerRidesAlong, List<long> tripOptionIds, Action<Trip> link,
            bool? roundTrip, string dropOffTime = null)
        {
            var quote = await QuoteVenueTripAsync(type, reserveId, userId, userPetIds, appointmentAt, new VenuePetResanRequest
            {
                Origin = origin,
                Destination = destination,
                FromAddress = fromAddress,
                ToAddress = toAddress,
                ScheduledLeadMinutes = leadMinutes,
                OwnerRidesAlong = ownerRidesAlong,
                RoundTrip = roundTrip,
                DropOffTime = dropOffTime,
                TripOptionIds = tripOptionIds
            });
            if (!quote.IsSuccess)
                return new BaseResultDto<TripDto>(false, quote.Messages, null);

            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await _context.AcquireTransactionLockAsync($"venue-petresan:{type}:{reserveId}");
            var conflict = await VenueTripConflictAsync(type, reserveId, userId);
            if (conflict != null)
                return new BaseResultDto<TripDto>(false, conflict, null);

            var trip = await StoreVenueTripAsync(userId, quote.Data, userPetIds, link, paidWithReserve: false);
            await transaction.CommitAsync();
            await AnnounceLinkedTripAsync(trip);
            return new BaseResultDto<TripDto>(true, mapper.Map<TripDto>(trip));
        }

        public Task<BaseResultDto<VenuePetResanDraft>> QuoteVenueTripAsync(
            PaymentCallbackTypeEnum type, long reserveId, long userId, long userPetId, DateTime appointmentAt, VenuePetResanRequest request) =>
            QuoteVenueTripAsync(type, reserveId, userId, new List<long> { userPetId }, appointmentAt, request);

        private async Task<BaseResultDto<VenuePetResanDraft>> QuoteVenueTripAsync(
            PaymentCallbackTypeEnum type, long reserveId, long userId, List<long> userPetIds, DateTime appointmentAt, VenuePetResanRequest request)
        {
            var invalid = ValidateLinkedTripInput(request.ScheduledLeadMinutes, request.Origin, request.Destination);
            if (invalid != null)
                return new BaseResultDto<VenuePetResanDraft>(false, invalid.Messages, null);

            var dropOffAt = appointmentAt;
            if (type == PaymentCallbackTypeEnum.CoachReserve && appointmentAt.TimeOfDay == TimeSpan.Zero)
            {
                if (!TimeSpan.TryParseExact(request.DropOffTime, "hh\\:mm", System.Globalization.CultureInfo.InvariantCulture, out var dropOffTime))
                    return new BaseResultDto<VenuePetResanDraft>(false, Resource.Notification.PansionDropOffTimeRequired, null);
                dropOffAt = appointmentAt.Date.Add(dropOffTime);
            }
            var departureAt = dropOffAt.AddMinutes(-request.ScheduledLeadMinutes);
            if (departureAt <= DateTime.Now)
                return new BaseResultDto<VenuePetResanDraft>(false, Resource.Notification.TripInsufficientTimeToAppointmentForInterval, null);

            var conflict = await VenueTripConflictAsync(type, reserveId, userId);
            if (conflict != null)
                return new BaseResultDto<VenuePetResanDraft>(false, conflict, null);

            var optionIds = request.TripOptionIds?.Distinct().ToList() ?? new List<long>();
            if (!await VenueTripOptionsAvailableAsync(optionIds))
                return new BaseResultDto<VenuePetResanDraft>(false, Resource.Notification.InvalidData, null);

            // Older clients omit this field and retain the round-trip behavior of the previous release.
            var roundTrip = request.RoundTrip ?? true;
            double price;
            try
            {
                price = await _priceCalculationService.CalculateTripPrice(new TripDto
                {
                    Origin = request.Origin,
                    Destination = request.Destination,
                    FromAddress = request.FromAddress,
                    ToAddress = request.ToAddress,
                    TripStartDateTime = departureAt,
                    RoundTrip = roundTrip,
                    UserPetIds = userPetIds,
                    TripOptionIds = optionIds
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Calculating price for {Type} reservation-linked trip (reserve {ReserveId}) failed.", type, reserveId);
                return new BaseResultDto<VenuePetResanDraft>(false, Resource.Notification.Unsuccess, null);
            }

            if (!double.IsFinite(price) || price <= 0)
                return new BaseResultDto<VenuePetResanDraft>(false, Resource.Notification.FinalPriceIsNotAvailable, null);

            return new BaseResultDto<VenuePetResanDraft>(true,
                new VenuePetResanDraft(request, appointmentAt, departureAt, userPetIds[0], price, PlatformFunded: true, RoundTrip: roundTrip));
        }

        public async Task<BaseResultDto<long>> CreatePaidVenueTripAsync(PaymentCallbackTypeEnum type, long reserveId, long userId, VenuePetResanDraft draft)
        {
            if (_context.CurrentTransaction == null)
                throw new InvalidOperationException("A bundled venue trip must be created in the reservation payment transaction.");

            var reservePaid = type switch
            {
                PaymentCallbackTypeEnum.ClinicReserve => await _context.ClinicReserves.AnyAsync(r => r.Id == reserveId && r.BookerId == userId && r.IsReserved && !r.IsCancel),
                PaymentCallbackTypeEnum.CoachReserve => await _context.CoachReserves.AnyAsync(r => r.Id == reserveId && r.BookerId == userId && r.IsReserved && !r.IsCancel),
                PaymentCallbackTypeEnum.GroomerReserve => await _context.GroomerReserves.AnyAsync(r => r.Id == reserveId && r.BookerId == userId && r.IsReserved && !r.IsCancel),
                _ => false
            };
            if (!reservePaid)
                return new BaseResultDto<long>(false, Resource.Notification.PaymentApplyResultToTargetFailed, 0);

            await _context.AcquireTransactionLockAsync($"venue-petresan:{type}:{reserveId}");
            var conflict = await VenueTripConflictAsync(type, reserveId, userId);
            if (conflict != null)
                return new BaseResultDto<long>(false, conflict, 0);

            var trip = await StoreVenueTripAsync(userId, draft, new List<long> { draft.UserPetId }, t =>
            {
                switch (type)
                {
                    case PaymentCallbackTypeEnum.ClinicReserve: t.ClinicReserveId = reserveId; break;
                    case PaymentCallbackTypeEnum.CoachReserve: t.CoachReserveId = reserveId; break;
                    case PaymentCallbackTypeEnum.GroomerReserve: t.GroomerReserveId = reserveId; break;
                    default: throw new ArgumentOutOfRangeException(nameof(type));
                }
            }, paidWithReserve: true);

            if (trip.WalletPrice > 0)
            {
                var walletResult = await _walletService.InsertUpdateTripAsync(
                    new WalletDto { Painding = false, Amount = trip.WalletPrice, UserId = userId, TripId = trip.Id }, true);
                if (!walletResult.IsSuccess)
                    return new BaseResultDto<long>(false, walletResult.Messages, 0);
            }
            return new BaseResultDto<long>(true, trip.Id);
        }

        public async Task AnnouncePaidVenueTripAsync(long tripId)
        {
            var trip = await _context.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tripId && t.IsPaid &&
                t.PaidWithReserve && t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested);
            if (trip != null)
                await AnnounceLinkedTripAsync(trip);
        }

        private async Task<string> VenueTripConflictAsync(PaymentCallbackTypeEnum type, long reserveId, long userId)
        {
            if (await _context.Trips.Where(LinkedPetResanTripHelper.ReserveMatch(type, reserveId))
                    .AnyAsync(s => s.TripStatusId != (long)TripStatusEnum.TripStatus_Canceled))
                return Resource.Notification.TripPetDeliveryAlreadyExistsForReserve;

            return await _context.Trips.AnyAsync(TripCurrentForUser(userId, DateTime.Now))
                ? Resource.Notification.YouAlreadyHaveOnlineTrip : null;
        }

        private async Task<bool> VenueTripOptionsAvailableAsync(List<long> optionIds) =>
            optionIds.Count == 0 || await _context.TripOptions.CountAsync(o => optionIds.Contains(o.Id) && o.Active && !o.Deleted) == optionIds.Count;

        private async Task<Trip> StoreVenueTripAsync(long userId, VenuePetResanDraft draft, List<long> userPetIds, Action<Trip> link, bool paidWithReserve)
        {
            var request = draft.Request;

            var trip = new Trip
            {
                Origin = new Point(request.Origin.x, request.Origin.y) { SRID = 4326 },
                Destination = new Point(request.Destination.x, request.Destination.y) { SRID = 4326 },
                FromAddress = request.FromAddress,
                ToAddress = request.ToAddress,
                UserId = userId,
                IsOnline = true,
                CreateDate = DateTime.Now,
                TripStartDateTime = draft.DepartureAt,
                DriverStatusId = (long)DriverStatusEnum.DriverStatus_Requested,
                TripStatusId = (long)TripStatusEnum.TripStatus_Requested,
                ScheduledLeadMinutes = request.ScheduledLeadMinutes,
                ScheduledDepartureAt = draft.DepartureAt,
                OwnerRidesAlong = request.OwnerRidesAlong,
                RoundTrip = draft.RoundTrip,
                ScheduledDispatched = false,
                PaidWithReserve = paidWithReserve,
                IsPaid = paidWithReserve || draft.PlatformFunded,
                Price = draft.Price,
                PaymentPrice = draft.PayablePrice,
                FromWallet = draft.WalletPrice > 0,
                WalletPrice = draft.WalletPrice
            };
            link(trip);
            if (draft.PlatformFunded)
                LinkedPetResanTripHelper.ApplyPlatformFunding(trip);

            if (request.TripOptionIds?.Count > 0)
            {
                trip.TripOptions = request.TripOptionIds.Distinct().Select(id => new TripOption { Id = id }).ToList();
                foreach (var option in trip.TripOptions)
                    _context.Entry(option).State = EntityState.Unchanged;
            }

            ApplyTripPets(trip, userPetIds, null);

            await _context.Trips.AddAsync(trip);
            await _context.SaveChangesAsync();
            return trip;
        }

        public async Task<BaseResultDto<TripVDto>> GetTripForGroomerReservationAsync(long groomerReserveId, long userId)
        {
            var trip = await _context.Trips
                .Include(s => s.Driver).ThenInclude(d => d.ProfilePicture)
                .Include(s => s.Driver).ThenInclude(d => d.CertificatePicture)
                .Include(s => s.Driver).ThenInclude(d => d.VehicleCardPicture)
                .Include(s => s.DriverStatus)
                .Include(s => s.TripStatus)
                .AsNoTracking()
                .Where(s => s.GroomerReserveId == groomerReserveId && s.UserId == userId)
                .OrderByDescending(s => s.Id)
                .FirstOrDefaultAsync();
            if (trip == null)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.NothingFound, null);
            return new BaseResultDto<TripVDto>(true, mapper.Map<TripVDto>(trip));
        }

        /// <summary>سفر پت رسانِ ثبت نام مدرسه؛ فقط دوره های حضوری با جلسه آینده قابل انتخاب هستند.</summary>
        public async Task<BaseResultDto<TripDto>> CreateReservationLinkedTripForSchoolAsync(TripSchoolReservationCreateDto dto, long userId)
        {
            if (dto.ScheduledLeadMinutes != 60 && dto.ScheduledLeadMinutes != 120)
                return new BaseResultDto<TripDto>(false, Resource.Notification.TripDriverMovementIntervalMustBe60Or120, null);
            if (dto.Origin == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseSetOrigin, null);
            if (dto.Destination == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.PleaseSetDestination, null);

            var reserve = await _context.SchoolReserves.AsNoTracking()
                .Include(r => r.SchoolCourse).ThenInclude(c => c.SchoolCourseSessions)
                .FirstOrDefaultAsync(r => r.Id == dto.SchoolReserveId && r.BookerId == userId && r.IsReserved && !r.IsCancel);
            if (reserve == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.NothingFound, null);

            // پترسان فقط برای دوره حضوری و اولین جلسه آینده معنا دارد؛ ویدیو و کلاس آنلاین مقصد فیزیکی ندارند.
            if (reserve.SchoolCourse?.CourseTypeId != 3)
                return new BaseResultDto<TripDto>(false, Resource.Notification.InvalidData, null);
            var session = reserve.SchoolCourse.SchoolCourseSessions?
                .Where(s => s.Active && !s.Deleted && ReservationScheduleValidator.TryGetServiceStartDateTime(s.SessionDate, s.StartTime, out _))
                .Select(s => new { Session = s, Start = GetSchoolSessionStart(s) })
                .Where(x => x.Start > DateTime.Now)
                .OrderBy(x => x.Start)
                .FirstOrDefault();
            if (session == null)
                return new BaseResultDto<TripDto>(false, Resource.Notification.NothingFound, null);

            var scheduledDepartureAt = session.Start.AddMinutes(-dto.ScheduledLeadMinutes);
            if (scheduledDepartureAt <= DateTime.Now)
                return new BaseResultDto<TripDto>(false, Resource.Notification.TripInsufficientTimeToAppointmentForInterval, null);
            if (await _context.Trips.AnyAsync(t => t.SchoolReserveId == dto.SchoolReserveId && t.TripStatusId != (long)TripStatusEnum.TripStatus_Canceled))
                return new BaseResultDto<TripDto>(false, Resource.Notification.TripPetDeliveryAlreadyExistsForReserve, null);

            if (await _context.Trips.AnyAsync(TripCurrentForUser(userId, DateTime.Now)))
                return new BaseResultDto<TripDto>(false, Resource.Notification.YouAlreadyHaveOnlineTrip, null);

            var optionIds = (dto.TripOptionIds ?? new List<long>()).Distinct().ToList();
            if (optionIds.Count != 0 && await _context.TripOptions.CountAsync(o => optionIds.Contains(o.Id) && o.Active && !o.Deleted) != optionIds.Count)
                return new BaseResultDto<TripDto>(false, Resource.Notification.InvalidData, null);

            var priceInput = new TripDto { Origin = dto.Origin, Destination = dto.Destination, FromAddress = dto.FromAddress, ToAddress = dto.ToAddress, TripStartDateTime = scheduledDepartureAt, TripOptionIds = optionIds };
            double price;
            try { price = await _priceCalculationService.CalculateTripPrice(priceInput); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Calculating price for school reservation-linked trip (reserve {ReserveId}) failed.", dto.SchoolReserveId);
                return new BaseResultDto<TripDto>(false, Resource.Notification.Unsuccess, null);
            }
            if (price <= 0)
                return new BaseResultDto<TripDto>(false, Resource.Notification.FinalPriceIsNotAvailable, null);

            var trip = new Trip
            {
                Origin = new Point(dto.Origin.x, dto.Origin.y) { SRID = 4326 },
                Destination = new Point(dto.Destination.x, dto.Destination.y) { SRID = 4326 },
                FromAddress = dto.FromAddress, ToAddress = dto.ToAddress, UserId = userId, IsOnline = true,
                CreateDate = DateTime.Now, TripStartDateTime = scheduledDepartureAt,
                DriverStatusId = (long)DriverStatusEnum.DriverStatus_Requested, TripStatusId = (long)TripStatusEnum.TripStatus_Requested,
                SchoolReserveId = dto.SchoolReserveId, ScheduledLeadMinutes = dto.ScheduledLeadMinutes,
                ScheduledDepartureAt = scheduledDepartureAt, OwnerRidesAlong = dto.OwnerRidesAlong,
                ScheduledDispatched = false, Price = price, PaymentPrice = price,
                TripOptions = optionIds.Select(id => new TripOption { Id = id }).ToList()
            };
            foreach (var option in trip.TripOptions) _context.Entry(option).State = EntityState.Unchanged;
            ApplyTripPets(trip, dto.UserPetIds, null);
            await _context.Trips.AddAsync(trip);
            await _context.SaveChangesAsync();
            await Application.Services.Setting.SmsSrv.AdminRegistrationSms.QueueTripAsync(_context, _logger, trip.Id);
            await BroadcastTripAvailableAsync(trip.Id);
            await _noticeService.CreateAsync(new NoticeCreateDto { Label = NoticeTypeLabels.TripDriverRequested, ActorUserId = trip.UserId, ReferenceType = "Trip", ReferenceId = trip.Id, DeduplicationKey = $"{NoticeTypeLabels.TripDriverRequested}:{trip.Id}" });
            return new BaseResultDto<TripDto>(true, mapper.Map<TripDto>(trip));
        }

        private static DateTime GetSchoolSessionStart(SchoolCourseSession session)
        {
            ReservationScheduleValidator.TryGetServiceStartDateTime(session.SessionDate, session.StartTime, out var start);
            return start;
        }

        public async Task<BaseResultDto<TripVDto>> GetTripForSchoolReservationAsync(long schoolReserveId, long userId)
        {
            var trip = await _context.Trips.Include(t => t.Driver).ThenInclude(d => d.ProfilePicture)
                .Include(t => t.Driver).ThenInclude(d => d.CertificatePicture)
                .Include(t => t.Driver).ThenInclude(d => d.VehicleCardPicture)
                .Include(t => t.DriverStatus).Include(t => t.TripStatus).AsNoTracking()
                .Where(t => t.SchoolReserveId == schoolReserveId && t.UserId == userId).OrderByDescending(t => t.Id).FirstOrDefaultAsync();
            return trip == null
                ? new BaseResultDto<TripVDto>(false, Resource.Notification.NothingFound, null)
                : new BaseResultDto<TripVDto>(true, mapper.Map<TripVDto>(trip));
        }

        // Job زمان‌بندی‌شده (Hangfire، روزی یک‌بار): برنامه‌های هفتگیِ فعالِ «سرویس پت‌رسان» رو می‌خونه
        // و برای «فردا» یک Trip واقعی می‌سازه، اگه از قبل برای همون تاریخ ساخته نشده باشه. این Trip
        // درست مثل بقیه‌ی حالت‌های پت‌رسان IsOnline=true و DriverId=null داره، پس از همون لحظه‌ی ساخت
        // در GET /api/Driver/TripAvailable به همه‌ی رانندگان Broadcast می‌شه — هیچ تخصیص دستیِ اجباری
        // در مسیر عادی نیست (اگه تا موعد حرکت هیچ راننده‌ای قبول نکنه، DispatchScheduledTripsAsync پایین‌تر
        // به ادمین یادآوری می‌ده تا از پنل TripChooseDriver دستی انتخاب کنه — این فقط یک fallback است).
        // هزینه هم بلافاصله و خودکار از کیف‌پول کسر می‌شه؛ اگه موجودی کافی نبود، همون occurrence
        // کنسل می‌شه و به کاربر اطلاع داده می‌شه، بدون این‌که به بقیه‌ی سرویس آسیبی بزنه.
        private static readonly Dictionary<DayOfWeek, int> PetResanServiceWeekDayNumbers = new()
        {
            [DayOfWeek.Saturday] = 1,
            [DayOfWeek.Sunday] = 2,
            [DayOfWeek.Monday] = 3,
            [DayOfWeek.Tuesday] = 4,
            [DayOfWeek.Wednesday] = 5,
            [DayOfWeek.Thursday] = 6,
            [DayOfWeek.Friday] = 7
        };

        // سرویس هفتگی بدون job شبانه: سفر نوبت‌ها هنگام «ثبت سرویس» ساخته می‌شود تا راننده‌ها همان لحظه قبول کنند؛
        // نوبت هفته‌ی بعدِ هر ردیف هم با تکمیل/لغو نوبت قبلی ساخته می‌شود (CreateNextServiceOccurrenceAsync).
        // حداقل فاصله‌ی زمانی تا حرکتِ اولین نوبت، برای فرصت قبول راننده.
        private const int ServiceMinLeadMinutes = 60;
        private const int ServiceReminderLeadMinutes = 60;

        /// <summary>پشتیبان یک‌باره (و دستی): برای هر ردیف فعالی که هیچ نوبت آینده‌ای ندارد، نزدیک‌ترین نوبت را می‌سازد.</summary>
        public async Task GeneratePetResanServiceTripsAsync()
        {
            await GenerateUpcomingOccurrencesAsync(null);
        }

        public async Task<int> GeneratePetResanServiceTripsForNewServiceAsync(long serviceId)
        {
            return await GenerateUpcomingOccurrencesAsync(serviceId);
        }

        private async Task<int> GenerateUpcomingOccurrencesAsync(long? onlyServiceId)
        {
            var runStart = DateTime.Now;
            var today = DateTime.Today;
            var earliest = runStart.AddMinutes(ServiceMinLeadMinutes);

            var schedules = await _context.PetResanServiceSchedules
                .Include(s => s.WeekDay)
                .Include(s => s.PetResanService).ThenInclude(service => service.TripOptions)
                .Include(s => s.PetResanService).ThenInclude(service => service.Pets)
                .Where(s => s.Active
                    && s.PetResanService.Active
                    && (onlyServiceId == null || s.PetResanServiceId == onlyServiceId)
                    && (s.PetResanService.EndDate == null || s.PetResanService.EndDate >= today))
                .AsNoTracking()
                .ToListAsync();

            foreach (var schedule in schedules)
            {
                var service = schedule.PetResanService;

                if (await _context.Trips.AnyAsync(t => t.PetResanServiceScheduleId == schedule.Id && t.TripStartDateTime > runStart))
                    continue;

                // نزدیک‌ترین تاریخِ همین روز هفته (از تاریخ شروع سرویس) که ساعت رفتش حداقل ServiceMinLeadMinutes بعد باشد
                DateTime? date = null;
                var from = service.StartDate.Date > today ? service.StartDate.Date : today;
                for (var offset = 0; offset < 15; offset++)
                {
                    var candidate = from.AddDays(offset);
                    if (PetResanServiceWeekDayNumbers[candidate.DayOfWeek] != schedule.WeekDay.Number)
                        continue;
                    if (!ReservationScheduleValidator.TryGetServiceStartDateTime(candidate, schedule.Time, out var at) || at <= earliest)
                        continue;
                    date = candidate;
                    break;
                }
                if (!date.HasValue || (service.EndDate.HasValue && date.Value > service.EndDate.Value.Date))
                    continue;

                await GenerateScheduleOccurrencesAsync(schedule, service, date.Value);
            }

            return await CountAndBroadcastNewOccurrencesAsync(runStart);
        }

        // رفت (و در صورت وجود ReturnTime برگشت) یک ردیف را برای یک تاریخ می‌سازد.
        // بدون ReturnTime: یک سفر «رفت‌وبرگشت»؛ با ReturnTime: دو سفر یک‌طرفه‌ی جدا (برگشت با IsReturnLeg=true).
        private async Task GenerateScheduleOccurrencesAsync(
            Entities.Entities.PetResanServiceField.PetResanServiceSchedule schedule,
            Entities.Entities.PetResanServiceField.PetResanService service,
            DateTime date)
        {
            var origin = new Point(service.Origin.X, service.Origin.Y) { SRID = 4326 };
            var destination = new Point(service.Destination.X, service.Destination.Y) { SRID = 4326 };
            var hasReturn = !string.IsNullOrWhiteSpace(schedule.ReturnTime);

            if (ReservationScheduleValidator.TryGetServiceStartDateTime(date, schedule.Time, out var departAt))
            {
                await GenerateOnePetResanTripAsync(
                    schedule, service, date, departAt, origin, destination,
                    service.FromAddress, service.ToAddress,
                    roundTrip: !hasReturn, isReturnLeg: false);
            }

            if (hasReturn && ReservationScheduleValidator.TryGetServiceStartDateTime(date, schedule.ReturnTime, out var returnAt))
            {
                await GenerateOnePetResanTripAsync(
                    schedule, service, date, returnAt, destination, origin,
                    service.ToAddress, service.FromAddress,
                    roundTrip: false, isReturnLeg: true);
            }
        }

        // فقط نوبت‌هایی که الان واقعاً در TripAvailable قابل قبول‌اند؛ یک پوش تجمیعی به رانندگان می‌رود.
        private async Task<int> CountAndBroadcastNewOccurrencesAsync(DateTime runStart)
        {
            var created = await _context.Trips.AsNoTracking().CountAsync(t =>
                t.PetResanServiceScheduleId != null
                && t.CreateDate >= runStart
                && t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested
                && t.DriverId == null);
            if (created > 0)
                await BroadcastServiceOccurrencesAsync(created);
            return created;
        }

        // بعد از تکمیل یا لغو یک نوبتِ سرویس، همان ردیف/جهت را برای هفته‌ی بعد می‌سازد (جایگزین job شبانه).
        // خطا هرگز مانع تکمیل/لغو خودِ سفر نمی‌شود.
        private async Task CreateNextServiceOccurrenceAsync(long tripId)
        {
            try
            {
                var trip = await _context.Trips.AsNoTracking()
                    .Include(t => t.PetResanServiceSchedule).ThenInclude(s => s.PetResanService).ThenInclude(s => s.TripOptions)
                    .Include(t => t.PetResanServiceSchedule).ThenInclude(s => s.PetResanService).ThenInclude(s => s.Pets)
                    .FirstOrDefaultAsync(t => t.Id == tripId);
                var schedule = trip?.PetResanServiceSchedule;
                var service = schedule?.PetResanService;
                if (service == null || !trip.TripStartDateTime.HasValue || !schedule.Active || !service.Active)
                    return;

                var runStart = DateTime.Now;
                var nextAt = trip.TripStartDateTime.Value.AddDays(7);
                while (nextAt <= runStart.AddMinutes(ServiceMinLeadMinutes))
                    nextAt = nextAt.AddDays(7);
                if (service.EndDate.HasValue && nextAt.Date > service.EndDate.Value.Date)
                    return;

                var hasReturn = !string.IsNullOrWhiteSpace(schedule.ReturnTime);
                var isReturnLeg = hasReturn && trip.IsReturnLeg && !trip.RoundTrip;
                var origin = new Point(service.Origin.X, service.Origin.Y) { SRID = 4326 };
                var destination = new Point(service.Destination.X, service.Destination.Y) { SRID = 4326 };

                await GenerateOnePetResanTripAsync(
                    schedule, service, nextAt.Date, nextAt,
                    isReturnLeg ? destination : origin, isReturnLeg ? origin : destination,
                    isReturnLeg ? service.ToAddress : service.FromAddress,
                    isReturnLeg ? service.FromAddress : service.ToAddress,
                    roundTrip: !hasReturn, isReturnLeg: isReturnLeg);

                await CountAndBroadcastNewOccurrencesAsync(runStart);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Creating the next weekly-service occurrence after trip {TripId} failed.", tripId);
            }
        }

        // Job روزانه (۲ ساعت قبل از job ساخت نوبت‌ها): نوبت‌های فردای سرویس‌های هفتگی‌ای که قرار است از کیف پول
        // کسر شوند (یعنی در همان سرویس قبلاً یک سفر پرداخت‌شده هست) را جمع می‌زند و اگر موجودی کیف پول کاربر
        // کمتر از مجموع است، یک پوش «کیف پول را شارژ کنید» می‌فرستد — تا نوبت به‌خاطر کمبود موجودی لغو نشود.
        // مجموع بر اساس کاربر است (چند سرویس یک کیف پول مشترک دارند). اولین پرداخت هر سرویس با خود کاربر است و اینجا نمی‌آید.
        public async Task SendPetResanWalletTopUpRemindersAsync()
        {
            var tomorrow = DateTime.Today.AddDays(1);
            var tomorrowDayNumber = PetResanServiceWeekDayNumbers[tomorrow.DayOfWeek];

            var schedules = await _context.PetResanServiceSchedules
                .Include(s => s.WeekDay)
                .Include(s => s.PetResanService).ThenInclude(service => service.TripOptions)
                .Where(s => s.Active
                    && s.WeekDay.Number == tomorrowDayNumber
                    && s.PetResanService.Active
                    && s.PetResanService.StartDate <= tomorrow
                    && (s.PetResanService.EndDate == null || s.PetResanService.EndDate >= tomorrow))
                .AsNoTracking()
                .ToListAsync();

            var neededByUser = new Dictionary<long, double>();
            var paidServiceCache = new Dictionary<long, bool>();

            foreach (var schedule in schedules)
            {
                var service = schedule.PetResanService;

                if (!paidServiceCache.TryGetValue(service.Id, out var hasPaid))
                {
                    hasPaid = await _context.Trips.AnyAsync(t =>
                        t.PetResanServiceSchedule.PetResanServiceId == service.Id && t.IsPaid);
                    paidServiceCache[service.Id] = hasPaid;
                }
                if (!hasPaid)
                    continue;

                var hasReturn = !string.IsNullOrWhiteSpace(schedule.ReturnTime);
                var legs = new List<(string Time, bool Reverse, bool RoundTrip)> { (schedule.Time, false, !hasReturn) };
                if (hasReturn)
                    legs.Add((schedule.ReturnTime, true, false));

                foreach (var leg in legs)
                {
                    if (!ReservationScheduleValidator.TryGetServiceStartDateTime(tomorrow, leg.Time, out var at))
                        continue;

                    if (await _context.Trips.AnyAsync(t => t.PetResanServiceScheduleId == schedule.Id && t.TripStartDateTime == at))
                        continue;

                    try
                    {
                        var from = leg.Reverse ? service.Destination : service.Origin;
                        var to = leg.Reverse ? service.Origin : service.Destination;
                        var price = await _priceCalculationService.CalculateTripPrice(new TripDto
                        {
                            Origin = new Application.Common.Dto.LocationPoint.PointDto(from.X, from.Y),
                            Destination = new Application.Common.Dto.LocationPoint.PointDto(to.X, to.Y),
                            FromAddress = leg.Reverse ? service.ToAddress : service.FromAddress,
                            ToAddress = leg.Reverse ? service.FromAddress : service.ToAddress,
                            TripStartDateTime = at,
                            RoundTrip = leg.RoundTrip,
                            TripOptionIds = service.TripOptions?.Select(option => option.Id).ToList() ?? new List<long>()
                        });
                        if (price > 0)
                            neededByUser[service.UserId] = neededByUser.GetValueOrDefault(service.UserId) + price;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Pricing PetResan service {ServiceId} leg for wallet top-up reminder failed.", service.Id);
                    }
                }
            }

            foreach (var (userId, needed) in neededByUser)
            {
                try
                {
                    var balance = await _walletService.GetAmountValueAsync(userId);
                    if (balance >= needed)
                        continue;

                    await SendPetResanWalletTopUpPushOnceAsync(userId, needed - balance);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Sending PetResan wallet top-up reminder to user {UserId} failed.", userId);
                }
            }
        }

        // حداکثر یک پوش «شارژ کیف پول» در روز برای هر کاربر (هم از job یادآوری و هم از لغوِ کمبود موجودی).
        private async Task SendPetResanWalletTopUpPushOnceAsync(long userId, double shortfall)
        {
            var today = DateTime.Today;
            var alreadySent = await _context.PushNotifications.AnyAsync(p =>
                p.UserId == userId
                && p.PushPattern.PushType.Label == nameof(PushTypeEnum.PushTripServiceWalletTopUp)
                && p.CreateDate >= today);
            if (alreadySent)
                return;

            await _pushNotificationService.SendPushAsync(
                PushTypeEnum.PushTripServiceWalletTopUp, userId,
                token1: Math.Ceiling(shortfall).ToString("N0", System.Globalization.CultureInfo.InvariantCulture));
        }

        // یک پوش تجمیعی «N سفر جدید» به همه‌ی رانندگان فعال (نه یک پوش برای هر نوبت)؛ نوبت‌های سرویس هفتگی نوع
        // خودرو ندارند و مستثنی‌سازی راننده هم ندارند، پس همه‌ی رانندگان تأییدشده مخاطب‌اند.
        private async Task BroadcastServiceOccurrencesAsync(int count)
        {
            try
            {
                var ownerIds = await _context.Drivers.AsNoTracking()
                    .Where(d => d.Deleted == false && d.Active && d.Approved)
                    .Select(d => d.OwnerId)
                    .Distinct()
                    .ToListAsync();

                foreach (var ownerId in ownerIds)
                {
                    await _pushNotificationService.SendPushAsync(
                        PushTypeEnum.PushTripServiceOccurrencesAvailable, ownerId,
                        token1: count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Broadcasting {Count} weekly-service trips to drivers failed.", count);
            }
        }

        // یک leg از سرویس پت‌رسان هفتگی (رفت، برگشت، یا رفت‌وبرگشتِ قدیمی) را قیمت می‌گذارد، Trip می‌سازد و از
        // کیف پول کسر می‌کند. تکرار (idempotency) با یکتاییِ (PetResanServiceScheduleId, TripStartDateTime) تضمین
        // می‌شود — رفت و برگشت چون ساعتِ دقیقشان فرق دارد با هم تداخل نمی‌کنند، ولی اجرای دوباره‌ی همین Job برای
        // همان روز هیچ‌کدام را تکراری نمی‌سازد.
        private async Task GenerateOnePetResanTripAsync(
            Entities.Entities.PetResanServiceField.PetResanServiceSchedule schedule,
            Entities.Entities.PetResanServiceField.PetResanService service,
            DateTime occurrenceDate,
            DateTime occurrenceAt,
            Point origin,
            Point destination,
            string fromAddress,
            string toAddress,
            bool roundTrip,
            bool isReturnLeg)
        {
            var alreadyGenerated = await _context.Trips.AnyAsync(t =>
                t.PetResanServiceScheduleId == schedule.Id &&
                t.TripStartDateTime == occurrenceAt);
            if (alreadyGenerated)
                return;

            var priceInput = new TripDto
            {
                Origin = new Application.Common.Dto.LocationPoint.PointDto(origin.X, origin.Y),
                Destination = new Application.Common.Dto.LocationPoint.PointDto(destination.X, destination.Y),
                FromAddress = fromAddress,
                ToAddress = toAddress,
                TripStartDateTime = occurrenceAt,
                RoundTrip = roundTrip,
                TripOptionIds = service.TripOptions?.Select(option => option.Id).ToList() ?? new List<long>()
            };

            var trip = new Trip
            {
                Origin = origin,
                Destination = destination,
                FromAddress = fromAddress,
                ToAddress = toAddress,
                UserId = service.UserId,
                IsOnline = true,
                RoundTrip = roundTrip,
                IsReturnLeg = isReturnLeg,
                OwnerRidesAlong = false,
                CreateDate = DateTime.Now,
                TripStartDateTime = occurrenceAt,
                DriverStatusId = (long)DriverStatusEnum.DriverStatus_Requested,
                TripStatusId = (long)TripStatusEnum.TripStatus_Requested,
                PetResanServiceScheduleId = schedule.Id,
                TripOptions = service.TripOptions?.Select(option => new TripOption { Id = option.Id }).ToList()
            };

            foreach (var option in trip.TripOptions ?? [])
                _context.Entry(option).State = EntityState.Unchanged;

            try
            {
                trip.Price = await _priceCalculationService.CalculateTripPrice(priceInput);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Calculating price for PetResanService occurrence (schedule {ScheduleId}, returnLeg {IsReturnLeg}) failed.", schedule.Id, isReturnLeg);
                return;
            }

            if (trip.Price <= 0)
            {
                _logger.LogError("Calculated price for PetResanService occurrence (schedule {ScheduleId}, returnLeg {IsReturnLeg}) was {Price} — skipping.", schedule.Id, isReturnLeg, trip.Price);
                return;
            }

            trip.PaymentPrice = trip.Price;

            var servicePetIds = (service.Pets != null && service.Pets.Any())
                ? service.Pets.Select(p => p.UserPetId).Distinct().ToList()
                : new List<long> { service.UserPetId };
            ApplyTripPets(trip, servicePetIds, null);

            // اولین پرداخت هر سرویس را خود کاربر انجام می‌دهد (بعد از قبول راننده، مثل بقیه‌ی حالت‌های پت‌رسان)؛
            // فقط نوبت‌های بعدی، وقتی پرداختِ قبلی در همین سرویس وجود دارد، از کیف پول کسر می‌شوند.
            var hasPaidTripBefore = await _context.Trips.AnyAsync(t =>
                t.PetResanServiceSchedule.PetResanServiceId == service.Id && t.IsPaid);

            await _context.Trips.AddAsync(trip);
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
            {
                DetachTripGraph(trip);
                _logger.LogInformation(
                    "Skipped duplicate PetResan service occurrence for schedule {ScheduleId} at {OccurrenceAt}.",
                    schedule.Id,
                    occurrenceAt);
                return;
            }

            await Application.Services.Setting.SmsSrv.AdminRegistrationSms.QueueTripAsync(_context, _logger, trip.Id);

            if (!hasPaidTripBefore)
            {
                await _noticeService.CreateAsync(new NoticeCreateDto
                {
                    Label = NoticeTypeLabels.TripDriverSelectionRequired,
                    ReferenceType = "Trip",
                    ReferenceId = trip.Id,
                    DeduplicationKey = $"{NoticeTypeLabels.TripDriverSelectionRequired}:{trip.Id}"
                });
                return;
            }

            trip.FromWallet = true;
            trip.WalletPrice = trip.Price;

            BaseResultDto<Application.Services.ProductSrvs.WalletSrv.Dto.WalletDto> walletResult;
            try
            {
                walletResult = await _walletService.InsertUpdateTripAsync(
                    new Application.Services.ProductSrvs.WalletSrv.Dto.WalletDto { Painding = false, Amount = trip.WalletPrice, UserId = service.UserId, TripId = trip.Id },
                    true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Charging wallet for PetResanService occurrence (trip {TripId}) failed.", trip.Id);
                walletResult = new BaseResultDto<Application.Services.ProductSrvs.WalletSrv.Dto.WalletDto>(false, null);
            }

            if (walletResult.IsSuccess)
            {
                trip.IsPaid = true;
                await _context.SaveChangesAsync();

                await _noticeService.CreateAsync(new NoticeCreateDto
                {
                    Label = NoticeTypeLabels.TripDriverSelectionRequired,
                    ReferenceType = "Trip",
                    ReferenceId = trip.Id,
                    DeduplicationKey = $"{NoticeTypeLabels.TripDriverSelectionRequired}:{trip.Id}"
                });
            }
            else
            {
                // موجودی کافی نیست: نوبت لغو نمی‌شود (وگرنه زنجیره‌ی نوبت‌های بعدی هم قطع می‌شد)؛ مثل اولین سفر پرداخت‌نشده
                // برای رانندگان نمایش داده می‌شود و کاربر بعد از قبول راننده خودش پرداخت می‌کند. پوش شارژ کیف پول هم می‌رود.
                trip.FromWallet = false;
                trip.WalletPrice = 0;
                await _context.SaveChangesAsync();

                try
                {
                    var balance = await _walletService.GetAmountValueAsync(service.UserId);
                    await SendPetResanWalletTopUpPushOnceAsync(service.UserId, Math.Max(trip.Price - balance, 0));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Sending wallet top-up push after insufficient-balance cancel (trip {TripId}) failed.", trip.Id);
                }

                await _noticeService.CreateAsync(new NoticeCreateDto
                {
                    Label = NoticeTypeLabels.PetResanServiceInsufficientWallet,
                    ActorUserId = service.UserId,
                    ReferenceType = "PetResanService",
                    ReferenceId = service.Id,
                    DeduplicationKey = $"{NoticeTypeLabels.PetResanServiceInsufficientWallet}:{schedule.Id}:{occurrenceDate:yyyyMMdd}:{(isReturnLeg ? "ret" : "go")}"
                });
            }
        }

        /// <summary>
        /// Job زمان‌بندی‌شده (Hangfire): دیگه خودکار نزدیک‌ترین راننده رو اختصاص نمی‌ده — چون سفرهای
        /// رزرویی از همون لحظه‌ی ثبت (نه فقط لحظه‌ی حرکت) Broadcast می‌شن و راننده‌ها می‌تونن زودتر قبول
        /// کنن (بخش CreateReservationLinkedTripAsync). این Job دو مرحله دارد، هر دو روی همه‌ی سفرهای
        /// تاریخ‌دار (رزروی *و* نوبت‌های سرویس هفتگی پت‌رسان — هر دو از TripStartDateTime استفاده می‌کنند،
        /// نه فقط ScheduledDepartureAt که سرویس هفتگی اصلاً پر نمی‌کند):
        ///  ۱) هشدار زودهنگام: ۱ ساعت مانده به حرکت، اگر هنوز راننده‌ای قبول نکرده، یک‌بار به ادمین یادآوری
        ///     می‌کند تا وقت کافی برای تخصیص دستی (پنل TripChooseDriver) داشته باشد.
        ///     (این بخش قبلاً وجود نداشت.)
        ///  ۲) هشدار نهایی: موعد حرکت رسیده و هنوز *هیچ* راننده‌ای قبول نکرده — همان رفتار قبلی، فقط حالا
        ///     برای سرویس هفتگی هم اعمال می‌شود (قبلاً به‌خاطر تکیه بر ScheduledDepartureAt، نوبت‌های سرویس
        ///     هفتگیِ بی‌راننده هرگز به ادمین گزارش نمی‌شدند).
        /// </summary>
        public async Task DispatchScheduledTripsAsync()
        {
            var now = DateTime.Now;
            var earlyWarningThreshold = now.AddHours(1);
            // ۱) هشدار زودهنگام (۱ ساعت مانده) - فقط Notice/push (بدون SMS، بدون تغییر ScheduledDispatched)
            var earlyWarningDue = await _context.Trips
                .Where(t =>
                    t.TripStartDateTime.HasValue &&
                    t.TripStartDateTime > now &&
                    t.TripStartDateTime <= earlyWarningThreshold &&
                    t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested &&
                    (!t.PaidWithReserve || t.IsPaid) &&
                    t.DriverId == null)
                .AsNoTracking()
                .ToListAsync();

            foreach (var trip in earlyWarningDue)
            {
                try
                {
                    await _noticeService.CreateAsync(new NoticeCreateDto { Label = NoticeTypeLabels.TripDriverSelectionRequired, ReferenceType = "Trip", ReferenceId = trip.Id, DeduplicationKey = $"EarlyDispatchWarning:{trip.Id}" });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Early admin warning for unaccepted scheduled/service trip {TripId} failed.", trip.Id);
                }
            }

            // ۲) هشدار نهایی (موعد حرکت رسیده)
            var due = await _context.Trips
                .Where(t =>
                    t.TripStartDateTime.HasValue &&
                    !t.ScheduledDispatched &&
                    t.TripStartDateTime <= now &&
                    t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested &&
                    (!t.PaidWithReserve || t.IsPaid) &&
                    t.DriverId == null)
                .AsTracking()
                .ToListAsync();

            if (due.Count == 0)
                return;

            foreach (var trip in due)
            {
                trip.ScheduledDispatched = true;

                try
                {
                    await _noticeService.CreateAsync(new NoticeCreateDto { Label = NoticeTypeLabels.TripDriverSelectionRequired, ReferenceType = "Trip", ReferenceId = trip.Id, DeduplicationKey = $"ScheduledDispatchReminder:{trip.Id}" });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Notifying admin about unaccepted scheduled trip {TripId} failed.", trip.Id);
                }
            }

            await _context.SaveChangesAsync();
        }

        // Job هر دقیقه: سفر درخواست‌شده‌ای که تا مهلتش (TripDriverTimeoutRules.CancelAt: فوری ۳۰ دقیقه بعد از ثبت، رزرو/سرویس
        // ۳۰ دقیقه مانده به حرکت) هیچ راننده‌ای نگرفته، لغو خودکار (System) می‌شود. هر سفر در تراکنش خودش و با UPDATE شرطی
        // (هنوز Requested) لغو می‌شود تا با قبولِ هم‌زمان راننده یا انتخاب دستی ادمین تداخل نکند. مبلغ پرداخت‌شده (نوبت‌های سرویس
        // از کیف پول پیش‌پرداخت می‌شوند) به کیف پول برمی‌گردد. لغو نوبت سرویس نوبت هفته‌ی بعد را می‌سازد (مثل لغو دستی ادمین).
        public async Task AutoCancelUnassignedTripsAsync()
        {
            var now = DateTime.Now;
            var earliestCandidate = now - TripDriverTimeoutRules.CancelAfterRequest;

            // سفرِ همراه رزرو که رزروش تا موعد حرکت پرداخت نشد (پرداخت رها شده): بی‌صدا بسته می‌شود.
            try
            {
                await SilentCancelAsync(_context.Trips.Where(t =>
                    t.PaidWithReserve && !t.IsPaid && t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested &&
                    t.ScheduledDepartureAt != null && t.ScheduledDepartureAt <= now));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Closing abandoned reserve-bundled trips failed.");
            }

            var candidates = await _context.Trips.AsNoTracking()
                .Where(t => t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested && (!t.PaidWithReserve || t.IsPaid) && t.CreateDate <= earliestCandidate)
                .Select(t => new { t.Id, t.CreateDate, t.ScheduledDepartureAt, t.PetResanServiceScheduleId, t.TripStartDateTime })
                .ToListAsync();

            var dueIds = candidates
                .Where(t => TripDriverTimeoutRules.CancelAt(
                    t.CreateDate,
                    TripDriverTimeoutRules.Departure(t.ScheduledDepartureAt, t.PetResanServiceScheduleId, t.TripStartDateTime)) <= now)
                .Select(t => t.Id)
                .ToList();

            foreach (var tripId in dueIds)
            {
                try
                {
                    await AutoCancelUnassignedTripAsync(tripId);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Auto-canceling unassigned trip {TripId} failed.", tripId);
                }
                finally
                {
                    (_context as DbContext)?.ChangeTracker.Clear();
                }
            }
        }

        private async Task AutoCancelUnassignedTripAsync(long tripId)
        {
            Trip trip;
            double refunded;
            await using (var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable))
            {
                var claimed = await _context.Trips
                    .Where(t => t.Id == tripId && t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(t => t.TripStatusId, (long)TripStatusEnum.TripStatus_Canceled)
                        .SetProperty(t => t.CancelInitiatorId, (int?)TripCancelInitiatorEnum.System)
                        .SetProperty(t => t.CancelReasonCodeId, (long?)null)
                        .SetProperty(t => t.CancelReasonDetail, Resource.Notification.TripAutoCanceledNoDriverAccepted)
                        .SetProperty(t => t.ProgressUpdateDate, DateTime.Now));
                if (claimed == 0)
                {
                    await transaction.RollbackAsync();
                    return;
                }

                trip = await _context.Trips.AsNoTracking().FirstAsync(t => t.Id == tripId);
                refunded = await RefundCanceledTripToWalletAsync(trip);
                await transaction.CommitAsync();
            }

            try
            {
                await _noticeService.CreateAsync(new NoticeCreateDto
                {
                    Label = NoticeTypeLabels.TripDriverSelectionRequired,
                    ActorUserId = trip.UserId,
                    ReferenceType = "Trip",
                    ReferenceId = trip.Id,
                    DeduplicationKey = $"AutoCancelNoDriver:{trip.Id}"
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Creating admin notice for auto-canceled trip {TripId} failed.", trip.Id);
            }

            try
            {
                // سفر فوری: کاربر صفحه‌ی «راننده پیدا نشد» (درخواست از ادمین/ثبت دوباره) را می‌بیند؛ رزرو/سرویس: پوش لغو سفر
                if (TripDriverTimeoutRules.IsInstant(trip.ScheduledDepartureAt, trip.PetResanServiceScheduleId))
                    await _pushNotificationService.SendPushAsync(PushTypeEnum.PushTripNoDriverTryAnotherOption, trip.UserId, token1: trip.Id.ToString());
                else
                    await _pushNotificationService.SendPushAsync(PushTypeEnum.PushTripCanceled, trip.UserId);

                // درخواست مستقیم به یک راننده که هنوز جواب نداده بود
                if (trip.DriverId.HasValue)
                {
                    var driver = await _context.Drivers.AsNoTracking().FirstOrDefaultAsync(d => d.Id == trip.DriverId.Value);
                    if (driver != null)
                        await _pushNotificationService.SendPushAsync(PushTypeEnum.PushTripCanceled, driver.OwnerId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Sending auto-cancel push for trip {TripId} failed.", trip.Id);
            }

            if (refunded > 0)
                _logger.LogInformation("Auto-canceled trip {TripId}: {Amount} refunded to wallet of user {UserId}.", trip.Id, refunded, trip.UserId);

            // دو روزِ پشت‌سرهم بی‌راننده ⇒ توقف سرویس؛ وگرنه نوبت هفته‌ی بعد (StopServiceAfterRepeatedNoDriverAsync)
            if (trip.PetResanServiceScheduleId.HasValue && !await StopServiceAfterRepeatedNoDriverAsync(trip.Id))
                await CreateNextServiceOccurrenceAsync(trip.Id);
        }

        // هر لغو سفر (کاربر، راننده، ادمین، لغو رزرو متصل، لغو خودکار) لغو و برگشت پول را با هم ذخیره می‌کند. اگر تراکنشی از بیرون
        // باز است (مثلاً لغو رزرو پانسیون/مدرسه/خدمت) داخل همان انجام می‌شود، وگرنه تراکنش Serializable خودش.
        private async Task<double> SaveCancellationWithRefundAsync(Trip trip)
        {
            if (_context.CurrentTransaction != null)
            {
                await _context.SaveChangesAsync();
                return await RefundCanceledTripToWalletAsync(trip);
            }

            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await _context.SaveChangesAsync();
            var refunded = await RefundCanceledTripToWalletAsync(trip);
            await transaction.CommitAsync();
            if (refunded > 0)
                _logger.LogInformation("Canceled trip {TripId}: {Amount} refunded to wallet of user {UserId}.", trip.Id, refunded, trip.UserId);
            return refunded;
        }

        // مبلغ پرداخت‌شده‌ی سفر لغوشده به کیف پول: کسرهای قطعی کیف پول برای همین سفر + پرداخت درگاهِ آنلاینِ اعمال‌شده (APPLIED یا
        // LEGACY_APPLIED؛ نه TEST_ و نه پرداخت نقدی/دستی). پرداخت موفقی که هنوز اعمال نشده این‌جا حساب نمی‌شود: آن را
        // RefundUnappliedToWalletAsync جدا برمی‌گرداند (وگرنه دوبار برمی‌گشت). یک‌بار برای هر سفر (ردیف دفتر TripCancelRefund:{id}).
        // باید داخل تراکنش صدا زده شود.
        private async Task<double> RefundCanceledTripToWalletAsync(Trip trip)
        {
            var ledgerName = Application.Services.ProductSrvs.WalletSrv.WalletDescriptionRules.TripCancelRefundName(trip.Id);
            if (await _context.Wallets.AsNoTracking().AnyAsync(w => w.Name == ledgerName && w.UserId == trip.UserId && !w.Deleted))
                return 0;

            var walletPaid = await _context.Wallets.AsNoTracking()
                .Where(w => w.TripId == trip.Id && w.UserId == trip.UserId && !w.IsIncrease && !w.Deleted && !w.Painding)
                .SumAsync(w => (double?)w.Amount) ?? 0;
            var tripIdText = trip.Id.ToString();
            var gatewayPaid = await _context.Payments.AsNoTracking()
                .Where(p => p.UserId == trip.UserId && p.IsSuccess == true && p.IsOnline && p.AppliedDate != null &&
                            (p.GatewayStatus == null || !p.GatewayStatus.StartsWith("TEST_")) &&
                            (p.TripId == trip.Id || (p.CallBackTypeLabel == nameof(PaymentCallbackTypeEnum.Trip) && p.CallBackId == tripIdText)))
                .SumAsync(p => (double?)p.Amount) ?? 0;

            // سفرِ همراه رزرو: پولش داخل پرداختِ خودِ رزرو بوده (ردیف Payment به نام رزرو ثبت شده)، پس مبلغ برگشتی همان مبلغ سفر است.
            var amount = trip.PaidWithReserve ? (trip.IsPaid ? trip.PaymentPrice : 0) : walletPaid + gatewayPaid;
            if (amount <= 0)
                return 0;

            var credit = await _walletService.InsertAsyncDto(new Application.Services.ProductSrvs.WalletSrv.Dto.WalletDto
            {
                Name = ledgerName,
                Amount = amount,
                IsIncrease = true,
                UserId = trip.UserId,
                Painding = false
            });
            if (!credit.IsSuccess)
                throw new InvalidOperationException($"Refunding canceled trip {trip.Id} to wallet failed.");
            return amount;
        }

        /// <summary>
        /// دکمه‌ی «ثبت درخواست» که کاربر بعد از دیدن پیام «راننده‌ای پیدا نشد» می‌زنه —
        /// از ادمین‌های پاستیل می‌خواد که خودشون دستی یک راننده برای این سفر انتخاب کنن
        /// (همون مکانیزم Notice که ChooseDriverAsync/پنل TripChooseDriver ازش استفاده می‌کنن).
        /// </summary>
        public async Task<BaseResultDto<TripVDto>> RequestAdminDriverSelectionAsync(long tripId, long userId)
        {
            var trip = await _context.Trips.FirstOrDefaultAsync(s => s.Id == tripId && s.UserId == userId);

            if (trip == null)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.NothingFound, null);

            if (trip.TripStatusId != (long)TripStatusEnum.TripStatus_Canceled ||
                trip.CancelInitiatorId != (int)TripCancelInitiatorEnum.System)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.TripCanBeRequestedOnlyForAutoCanceledTrip, null);

            await _noticeService.CreateAsync(new NoticeCreateDto
            {
                Label = NoticeTypeLabels.TripDriverSelectionRequired,
                ActorUserId = trip.UserId,
                ReferenceType = "Trip",
                ReferenceId = trip.Id,
                DeduplicationKey = $"UserRequestedAdminHelp:{trip.Id}"
            });

            return await FindAsyncVDto(trip.Id);
        }
    }
}
