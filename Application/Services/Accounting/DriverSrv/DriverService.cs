using Application.Common.Security;
using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Common.Interface;
using Application.Common.Service;
using Application.Services.Accounting.DriverSrv.Dto;
using Application.Services.Accounting.DriverSrv.Iface;
using Application.Services.Accounting.UserSrv.Iface;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Setting.NoticeSrv;
using Application.Services.Setting.NoticeSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using AutoMapper;
using DocumentFormat.OpenXml.Office.CustomUI;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace Application.Services.Accounting.DriverSrv
{
    public class DriverService : CommonSrv<Driver, DriverDto>, IDriverService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IUserService _userService;
        private readonly ICurrentUserHelper _currentUser;
        private readonly INoticeService _noticeService;
        private readonly IPushNotificationService _pushNotificationService;
        private readonly ILogger<DriverService> _logger;
        public DriverService(IDataBaseContext _context, IMapper mapper, IUserService userService, ICurrentUserHelper currentUser, INoticeService noticeService, IPushNotificationService pushNotificationService, ILogger<DriverService> logger) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            this._userService = userService;
            this._currentUser = currentUser;
            this._noticeService = noticeService;
            this._pushNotificationService = pushNotificationService;
            this._logger = logger;
        }

        public async Task<BaseResultDto<DriverVDto>> FindAsyncVDto(long id)
        {
            var item = await _context.Drivers.Include(s => s.CertificatePicture).Include(s => s.ProfilePicture).Include(s => s.VehicleCardPicture).Include(s => s.CertificateBackPicture).Include(s => s.VehicleCardBackPicture).Include(s => s.City).ThenInclude(s => s.State).Include(s => s.Neighborhood).Include(s => s.Owner).Include(s => s.Status).Include(s => s.VehicleType).FirstOrDefaultAsync(s => s.Id == id && !s.Deleted);
            if (item != null)
            {
                return new BaseResultDto<DriverVDto>(true, mapper.Map<DriverVDto>(item));
            }
            return new BaseResultDto<DriverVDto>(false, mapper.Map<DriverVDto>(item));
        }

        public DriverSearchDto Search(DriverInputDto baseSearchDto)
        {
            var model = _context.Drivers.Include(s => s.CertificatePicture).Include(s => s.ProfilePicture).Include(s => s.VehicleCardPicture).Include(s => s.CertificateBackPicture).Include(s => s.VehicleCardBackPicture).Include(s => s.City).ThenInclude(s => s.State).Include(s => s.Neighborhood).Include(s => s.Owner).Include(s => s.Status).Include(s => s.VehicleType).AsQueryable().Where(s => !s.Deleted);

            if (baseSearchDto.Available.HasValue)
            {
                model = model.Where(s => s.Active == baseSearchDto.Available.Value);
            }
            if (baseSearchDto.NeighborhoodId.HasValue)
            {
                model = model.Where(s => s.Neighborhood.Id == baseSearchDto.NeighborhoodId.Value);
            }
            if (baseSearchDto.CityId.HasValue)
            {
                model = model.Where(s => s.City.Id == baseSearchDto.CityId.Value);
            }
            if (baseSearchDto.StatusId.HasValue)
            {
                model = model.Where(s => s.StatusId == baseSearchDto.StatusId.Value);
            }
            if (baseSearchDto.VehicleTypeId.HasValue)
            {
                model = model.Where(s => s.VehicleTypeId == baseSearchDto.VehicleTypeId.Value);
            }
            if (baseSearchDto.Approved.HasValue)
            {
                model = model.Where(s => s.Approved == baseSearchDto.Approved.Value);
            }
            if (baseSearchDto.OwnerId.HasValue)
            {
                model = model.Where(s => s.Owner.Id == baseSearchDto.OwnerId.Value);
            }
            if (!string.IsNullOrEmpty(baseSearchDto.Q))
            {
                model = model.Where(s => s.Name.Contains(baseSearchDto.Q));
            }
            if (!string.IsNullOrEmpty(baseSearchDto.Vehicle))
            {
                model = model.Where(s => s.Vehicle.Contains(baseSearchDto.Vehicle));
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
            return new DriverSearchDto(baseSearchDto, model, mapper);
        }
        public override async Task<BaseResultDto<DriverDto>> InsertAsyncDto(DriverDto dto)
        {
            try
            {
                var modelCheker = await InsertCheckerAsync(dto);
                if (!modelCheker.IsSuccess)
                {
                    return new BaseResultDto<DriverDto>(false, dto);
                }
                else
                {
                    var isAdmin = SuperAdminIdentity.IsBuiltInAdminRole(_currentUser.CurrentUser?.RoleId);

                    var item = mapper.Map<Driver>(dto);
                    if (!isAdmin)
                    {
                        item.StatusId = (long)DriverRequestStatusEnum.DriverRequestStatus_Requested;
                        item.Active = false;
                        item.Approved = false;
                        item.Rate = 0;
                        item.AdminDetail = null;
                    }
                    await _context.Drivers.AddAsync(item);
                    await _context.SaveChangesAsync();
                    try
                    {
                        await _noticeService.CreateAsync(new NoticeCreateDto { Label = NoticeTypeLabels.DriverSubmitted, ActorUserId = item.OwnerId, ReferenceType = "Driver", ReferenceId = item.Id, DeduplicationKey = $"{NoticeTypeLabels.DriverSubmitted}:{item.Id}", Metadata = new Dictionary<string, string> { { "driverName", item.Name } } });
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Creating admin notice for driver request {DriverId} failed.", item.Id);
                    }
                    return new BaseResultDto<DriverDto>(true, mapper.Map<DriverDto>(item));

                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Creating driver request for owner {OwnerId} failed.", dto?.OwnerId);
                return new BaseResultDto<DriverDto>(false, Resource.Notification.DriverRegistrationFailedCheckForm, dto);
            }
        }
        public Task<BaseResultDto> InsertCheckerAsync(DriverDto dto) => ValidateDriverFieldsAsync(dto, excludeDriverId: null);

        private async Task<BaseResultDto> ValidateDriverFieldsAsync(DriverDto dto, long? excludeDriverId)
        {
            dto.Phone = await dto.Phone?.Trim().ToEnglishDigitsAsync();
            var errors = new List<Tuple<string, string>>();

            if (string.IsNullOrEmpty(dto.Name))
            {
                errors.Add(new Tuple<string, string>(Resource.Notification.PleaseEnterTheName, nameof(dto.Name)));
            }
            if (string.IsNullOrEmpty(dto.Phone))
            {
                errors.Add(new Tuple<string, string>(Resource.Notification.PleaseEnterThePhone, nameof(dto.Phone)));
            }
            if (string.IsNullOrEmpty(dto.Vehicle))
            {
                errors.Add(new Tuple<string, string>(Resource.Notification.PleaseEnterTheVehicle, nameof(dto.Vehicle)));
            }
            if (string.IsNullOrEmpty(dto.LicensePlateNumber))
            {
                errors.Add(new Tuple<string, string>(Resource.Notification.PleaseEnterTheLicensePlateNumber, nameof(dto.LicensePlateNumber)));
            }
            if (dto.OwnerId <= 0 || !await _context.Users.AnyAsync(s => s.Id == dto.OwnerId && !s.Deleted))
                errors.Add(Tuple.Create(Resource.Notification.DriverRequesterUserInvalid, nameof(dto.OwnerId)));
            if (dto.CityId <= 0 || !await _context.Cities.AnyAsync(s => s.Id == dto.CityId))
                errors.Add(Tuple.Create(Resource.Notification.DriverSelectedCityInvalid, nameof(dto.CityId)));
            if (dto.NeighborhoodId.HasValue &&
                !await _context.Neighborhoods.AnyAsync(s => s.Id == dto.NeighborhoodId.Value && s.CityId == dto.CityId))
                errors.Add(Tuple.Create(Resource.Notification.DriverSelectedNeighborhoodNotInCity, nameof(dto.NeighborhoodId)));
            if (!dto.CertificatePictureId.HasValue || dto.CertificatePictureId.Value <= 0 ||
                !await _context.Pictures.AnyAsync(s => s.Id == dto.CertificatePictureId.Value))
                errors.Add(Tuple.Create(Resource.Notification.DriverCertificatePictureRequired, nameof(dto.CertificatePictureId)));
            if (!dto.VehicleCardPictureId.HasValue || dto.VehicleCardPictureId.Value <= 0 ||
                !await _context.Pictures.AnyAsync(s => s.Id == dto.VehicleCardPictureId.Value))
                errors.Add(Tuple.Create(Resource.Notification.DriverVehicleCardPictureRequired, nameof(dto.VehicleCardPictureId)));
            if (dto.ProfilePictureId.HasValue && dto.ProfilePictureId.Value > 0 &&
                !await _context.Pictures.AnyAsync(s => s.Id == dto.ProfilePictureId.Value))
                errors.Add(Tuple.Create(Resource.Notification.DriverProfilePictureInvalid, nameof(dto.ProfilePictureId)));
            if (dto.CertificateBackPictureId.HasValue && dto.CertificateBackPictureId.Value > 0 &&
                !await _context.Pictures.AnyAsync(s => s.Id == dto.CertificateBackPictureId.Value))
                errors.Add(Tuple.Create(Resource.Notification.DriverCertificateBackPictureInvalid, nameof(dto.CertificateBackPictureId)));
            if (dto.VehicleCardBackPictureId.HasValue && dto.VehicleCardBackPictureId.Value > 0 &&
                !await _context.Pictures.AnyAsync(s => s.Id == dto.VehicleCardBackPictureId.Value))
                errors.Add(Tuple.Create(Resource.Notification.DriverVehicleCardBackPictureInvalid, nameof(dto.VehicleCardBackPictureId)));
            if (dto.Rate != 0 && (dto.Rate > 5 || dto.Rate < 1))
                errors.Add(Tuple.Create(Resource.Notification.TheRangeEnteredIsNotCorrect, nameof(dto.Rate)));
            if (dto.OwnerId > 0 && await _context.Drivers.AnyAsync(s => s.OwnerId == dto.OwnerId && !s.Deleted && (!excludeDriverId.HasValue || s.Id != excludeDriverId.Value)))
                errors.Add(Tuple.Create(Resource.Notification.AlreadyIsDriver, nameof(dto.OwnerId)));
            if (errors.Any())
            {
                return new BaseResultDto(isSuccess: false, messages: errors);
            }
            return new BaseResultDto(true);
        }
        public override BaseResultDto UpdateDto(DriverDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<DriverDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                {
                    return modelCheker;
                }
                else
                {
                    var driver = _context.Drivers.AsTracking().FirstOrDefault(x => x.Id == dto.Id && !x.Deleted);
                    if (driver == null)
                    {
                        return new BaseResultDto(isSuccess: false, val: Resource.Notification.NothingFound);
                    }
                    mapper.Map(dto, driver);
                    _context.SaveChanges();
                    return new BaseResultDto(isSuccess: true);
                }
            }
            catch (Exception ex)
            {
                return new BaseResultDto(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex));
            }
        }

        public async Task<BaseResultDto> UpdateAsyncDto(DriverDto dto)
        {
            var checker = await ValidateDriverFieldsAsync(dto, excludeDriverId: dto.Id);
            if (!checker.IsSuccess)
                return checker;

            var result = UpdateDto(dto);
            if (result.IsSuccess)
                await _noticeService.CreateAsync(new NoticeCreateDto { Label = NoticeTypeLabels.DriverUpdated, ActorUserId = dto.OwnerId, ReferenceType = "Driver", ReferenceId = dto.Id, DeduplicationKey = $"{NoticeTypeLabels.DriverUpdated}:{dto.Id}:{DateTime.UtcNow.Ticks}", Metadata = new Dictionary<string, string> { { "driverName", dto.Name } } });
            return result;
        }

        public async Task<BaseResultDto> DeleteAsync(long id)
        {
            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            var driver = await _context.Drivers.AsTracking().FirstOrDefaultAsync(d => d.Id == id);
            if (driver == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (driver.Deleted)
                return new BaseResultDto(true);

            var hasOpenTrip = await _context.Trips.AnyAsync(t =>
                t.DriverId == id &&
                (t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested ||
                 (t.TripStatusId == (long)TripStatusEnum.TripStatus_Accepted &&
                  t.ProgressStageId != (int)TripProgressStageEnum.ArrivedDestination)));
            if (hasOpenTrip)
                return new BaseResultDto(false, "این راننده سفرِ باز دارد. پس از پایان سفر یا واگذاری آن به رانندهٔ دیگر، حذف را انجام دهید.");

            driver.Deleted = true;
            driver.Active = false;
            driver.OnlineExpiresAtUtc = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return new BaseResultDto(true);
        }

        public async Task<BaseResultDto> ResubmitAsyncDto(DriverDto dto, long ownerId)
        {
            if (dto == null || dto.Id <= 0)
                return new BaseResultDto(false, Resource.Notification.DriverRequestIdInvalid);

            dto.OwnerId = ownerId;
            var checker = await ValidateDriverFieldsAsync(dto, excludeDriverId: dto.Id);
            if (!checker.IsSuccess)
                return checker;

            var item = await _context.Drivers
                .AsTracking()
                .FirstOrDefaultAsync(s => s.Id == dto.Id && s.OwnerId == ownerId && !s.Deleted);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.AccessDenied);

            var previousRate = item.Rate;
            mapper.Map(dto, item);
            item.OwnerId = ownerId;
            item.StatusId = (long)DriverRequestStatusEnum.DriverRequestStatus_Requested;
            item.Active = false;
            item.Approved = false;
            item.Rate = previousRate;
            item.AdminDetail = null;
            await _context.SaveChangesAsync();

            try
            {
                await _noticeService.CreateAsync(new NoticeCreateDto
                {
                    Label = NoticeTypeLabels.DriverUpdated,
                    ActorUserId = ownerId,
                    ReferenceType = "Driver",
                    ReferenceId = item.Id,
                    DeduplicationKey = $"{NoticeTypeLabels.DriverUpdated}:{item.Id}:{DateTime.UtcNow.Ticks}",
                    Metadata = new Dictionary<string, string> { { "driverName", item.Name } }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Creating admin notice for resubmitted driver {DriverId} failed.", item.Id);
            }

            return new BaseResultDto(true);
        }

        public async Task<BaseResultDto> DriverUpdateStatusAsyncDto(DriverUpdateStatusDto dto)
        {
            if (dto.StatusId != (long)DriverRequestStatusEnum.DriverRequestStatus_Accepted &&
                dto.StatusId != (long)DriverRequestStatusEnum.DriverRequestStatus_Rejected)
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            if (dto.StatusId == (long)DriverRequestStatusEnum.DriverRequestStatus_Rejected &&
                string.IsNullOrWhiteSpace(dto.AdminDetail))
                return new BaseResultDto(false, Resource.Notification.PleaseEnterTheAdminDetail);

            var driver = await _context.Drivers
                .AsTracking()
                .FirstOrDefaultAsync(s => s.Id == dto.Id && !s.Deleted);
            if (driver == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            var approved = dto.StatusId == (long)DriverRequestStatusEnum.DriverRequestStatus_Accepted;
            driver.StatusId = dto.StatusId;
            driver.Approved = approved;
            driver.Active = approved;
            driver.AdminDetail = approved ? null : dto.AdminDetail.Trim();
            await _context.SaveChangesAsync();

            try
            {
                await _pushNotificationService.SendPushAsync(
                    approved ? PushTypeEnum.PushDriverRequestApproved : PushTypeEnum.PushDriverRequestRejected,
                    driver.OwnerId,
                    token1: driver.Name,
                    token2: driver.AdminDetail);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Sending driver decision push for {DriverId} failed.", driver.Id);
            }

            return new BaseResultDto(true);
        }

        public BaseResultDto DriverUpdateStatusDto(DriverUpdateStatusDto dto)
        {
            try
            {
                var driver = _context.Drivers.FirstOrDefault(x => x.Id == dto.Id);
                if (dto.StatusId == (long)DriverRequestStatusEnum.DriverRequestStatus_Rejected)
                {
                    if (string.IsNullOrEmpty(dto.AdminDetail))
                    {
                        new Tuple<string, string>(Resource.Notification.PleaseEnterTheAdminDetail, nameof(dto.AdminDetail));
                    }
                    driver.AdminDetail = dto.AdminDetail;
                    driver.StatusId = dto.StatusId;
                    driver.Approved = false;
                }
                else
                {
                    driver.StatusId = dto.StatusId;
                    driver.Approved = true;
                }
                _context.Drivers.Update(driver);
                _context.SaveChanges();
                return new BaseResultDto(isSuccess: true);
            }
            catch (Exception ex)
            {
                return new BaseResultDto(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex));
            }
        }
    }
}
