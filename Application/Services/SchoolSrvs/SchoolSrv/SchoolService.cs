using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Common.Service;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Common.Helpers;
using Application.Services.CommonSrv.SearchSrv.Dto;
using Application.Services.Filing.PictureSrv.Dto;
using Application.Services.SchoolSrvs.SchoolSrv.Dto;
using System.Collections.Generic;
using Application.Services.SchoolSrvs.SchoolSrv.Iface;
using AutoMapper;
using Entities.Entities.SchoolField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.SchoolSrvs.SchoolSrv
{
    public class SchoolService : CommonSrv<School, SchoolDto>, ISchoolService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IPushNotificationService _pushNotificationService;
        private readonly ILogger<SchoolService> _logger;
        private readonly Application.Services.Setting.NoticeSrv.IVenueReviewNotifier _reviewNotifier;

        private readonly Application.Services.Setting.MessageSenderSrv.IVenueRegistrationSms _registrationSms;

        public SchoolService(IDataBaseContext _context, IMapper mapper, IPushNotificationService pushNotificationService, ILogger<SchoolService> logger, Application.Services.Setting.NoticeSrv.IVenueReviewNotifier reviewNotifier = null, Application.Services.Setting.MessageSenderSrv.IVenueRegistrationSms registrationSms = null) : base(_context, mapper)
        {
            _registrationSms = registrationSms;
            this._context = _context;
            this.mapper = mapper;
            this._pushNotificationService = pushNotificationService;
            this._logger = logger;
            this._reviewNotifier = reviewNotifier;
        }

        public async Task<BaseResultDto<SchoolVDto>> FindAsyncVDto(long id, bool includeDeleted = false)
        {
            var item = await _context.Schools
                .Include(s => s.Picture)
                .Include(s => s.Provider).ThenInclude(p => p.User)
                .Include(s => s.City).ThenInclude(s => s.State)
                .Include(s => s.SchoolCourses.Where(c => !c.Deleted))
                .Include(s => s.SchoolPictures.Where(p => !p.Deleted)).ThenInclude(p => p.Picture)
                .FirstOrDefaultAsync(s => s.Id == id && (includeDeleted || !s.Deleted));
            if (item != null)
            {
                var result = mapper.Map<SchoolVDto>(item);
                if (item.ProviderId.HasValue)
                {
                    var members = await _context.ProviderUsers.AsNoTracking()
                        .Where(member => member.ProviderId == item.ProviderId.Value && member.Active && !member.Deleted && member.UserAccept == true
                            && !member.User.Deleted && !member.User.Locked)
                        .Include(member => member.User).ThenInclude(user => user.Picture)
                        .OrderBy(member => member.Id).ToListAsync();
                    result.Members = members.Select(member => new Application.Services.PansionSrvs.PansionSrv.Dto.PublicVenueMemberDto
                    {
                        Id = member.Id,
                        User = new Application.Services.PansionSrvs.PansionSrv.Dto.PublicVenueMemberUserDto
                        {
                            Id = member.UserId, FullName = $"{member.User.FirstName} {member.User.LastName}".Trim(),
                            Expertise = member.User.Expertise,
                            Picture = mapper.Map<Application.Services.Filing.PictureSrv.Dto.PictureVDto>(member.User.Picture)
                        }
                    }).ToList();
                }
                return new BaseResultDto<SchoolVDto>(true, result);
            }
            return new BaseResultDto<SchoolVDto>(false, mapper.Map<SchoolVDto>(item));
        }

        public SchoolSearchDto Search(SchoolInputDto baseSearchDto, bool onlyDeleted = false)
        {
            var model = _context.Schools
                .Include(s => s.Picture)
                .Include(s => s.Provider).ThenInclude(p => p.User)
                .Include(s => s.City).ThenInclude(s => s.State)
                .AsQueryable();
            // حذف‌شده‌ها فقط وقتی ادمین صریحاً بخواهد (onlyDeleted) دیده می‌شوند؛ برای بقیه‌ی فراخوان‌ها هرگز.
            model = onlyDeleted ? model.Where(s => s.Deleted) : model.Where(s => !s.Deleted);

            if (baseSearchDto.ProviderId.HasValue)
                model = model.Where(s => s.ProviderId == baseSearchDto.ProviderId.Value);
            if (baseSearchDto.OwnerUserId.HasValue)
                model = model.Where(s => ((s.Provider != null && s.Provider.UserId == baseSearchDto.OwnerUserId.Value && !s.Provider.Deleted) ));
            if (baseSearchDto.Approve.HasValue)
                model = model.Where(s => s.Approve == baseSearchDto.Approve.Value);
            if (baseSearchDto.ShowToSite.HasValue)
                model = model.Where(s => s.ShowToSite == baseSearchDto.ShowToSite.Value);
            if (baseSearchDto.StateId.HasValue)
                model = model.Where(s => s.StateId == baseSearchDto.StateId.Value);
            if (baseSearchDto.CityId.HasValue)
                model = model.Where(s => s.CityId == baseSearchDto.CityId.Value);
            if (baseSearchDto.Suggested.HasValue)
                model = model.Where(s => s.Suggested == baseSearchDto.Suggested.Value);
            if (baseSearchDto.Available.HasValue)
                model = model.Where(s => s.Active == baseSearchDto.Available.Value);
            if (!string.IsNullOrWhiteSpace(baseSearchDto.Q))
                model = model.Where(s => s.Name.Contains(baseSearchDto.Q));

            model = baseSearchDto.SortBy switch
            {
                Common.Enumerable.SortEnum.Old => model.OrderBy(s => s.Id),
                Common.Enumerable.SortEnum.MoreVisit => model.OrderByDescending(s => s.RateAvg),
                Common.Enumerable.SortEnum.LessVisit => model.OrderBy(s => s.RateAvg),
                _ => model.OrderByDescending(s => s.Id),
            };

            return new SchoolSearchDto(baseSearchDto, model, mapper);
        }

        // موقعیت دقیق مدرسه الزامی است (ثبت و ویرایش)؛ null یعنی معتبر
        private static string ValidateLocation(SchoolDto dto)
        {
            if (dto?.Location == null)
                return Resource.Notification.SchoolPleaseSelectLocation;
            if (dto.Location.x < -180 || dto.Location.x > 180 || dto.Location.y < -90 || dto.Location.y > 90)
                return Resource.Notification.SchoolLocationCoordinatesNotValid;
            return null;
        }

        // کمیسیون در فرم ویرایش نیست و فقط با مسیر کمیسیون عوض می‌شود.
        protected override void OnBeforeUpdateSave(School item)
        {
            _context.Entry(item).Property(nameof(School.CommissionPercent)).IsModified = false;
        }

        public async Task<BaseResultDto> UpdateCommissionAsync(SchoolCommissionDto dto)
        {
            if (dto == null || dto.CommissionPercent < 0 || dto.CommissionPercent > 100)
                return new BaseResultDto(false, Resource.Notification.InvalidData);
            var item = await _context.Schools.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id && !s.Deleted);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            item.CommissionPercent = dto.CommissionPercent;
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        public override BaseResultDto UpdateDto(SchoolDto dto)
        {
            var locationError = ValidateLocation(dto);
            if (locationError != null)
                return new BaseResultDto(false, locationError);
            if (!dto.ProviderId.HasValue)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (dto.ProviderId.HasValue && !_context.Providers.Any(p => p.Id == dto.ProviderId.Value && !p.Deleted))
                return new BaseResultDto(false, Resource.Notification.ProviderNotFound);
            return base.UpdateDto(dto);
        }

        public override async Task<BaseResultDto<SchoolDto>> InsertAsyncDto(SchoolDto dto)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.Name))
                return new BaseResultDto<SchoolDto>(false, Resource.Notification.PleaseEnterTheName, dto);

            var locationError = ValidateLocation(dto);
            if (locationError != null)
                return new BaseResultDto<SchoolDto>(false, locationError, dto);

            // دست‌کم یک مالک لازم است (کنترلر از SchoolOwnershipService پر می‌کند؛ ادمین هم باید یکی را بدهد)
            if (!dto.ProviderId.HasValue)
                return new BaseResultDto<SchoolDto>(false, Resource.Notification.NothingFound, dto);
            if (dto.ProviderId.HasValue && !await _context.Providers.AnyAsync(p => p.Id == dto.ProviderId.Value && !p.Deleted))
                return new BaseResultDto<SchoolDto>(false, Resource.Notification.ProviderNotFound, dto);

            var item = mapper.Map<School>(dto);
            item.Active = false;
            item.Approve = false;
            item.ApprovalValue = null;
            item.ShowToSite = false;
            item.Suggested = false;
            item.CommentCount = 0;
            item.RateAvg = 0;
            item.RateCount = 0;

            await _context.Schools.AddAsync(item);
            await _context.SaveChangesAsync();
            // مدرسه‌ی تازه تا تأیید ادمین غیرفعال است (ثبتِ خودِ ادمین در NoticeEventService نادیده گرفته می‌شود)
            if (_reviewNotifier != null)
                await _reviewNotifier.VenueSubmittedAsync("School", item.Id, item.Name, null);
            if (_registrationSms != null)
                await _registrationSms.SendAsync(Application.Services.Setting.MessageSenderSrv.VenueRegistrationKind.School, item.Name, null, item.ProviderId);
            return new BaseResultDto<SchoolDto>(true, mapper.Map<SchoolDto>(item));
        }

        public BaseResultDto UpdateSchoolActiveDto(SchoolActiveDto dto, long? ownedSchoolId = null)
        {
            var item = _context.Schools.FirstOrDefault(s => s.Id == dto.Id && !s.Deleted);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (ownedSchoolId.HasValue && item.Id != ownedSchoolId.Value)
                return new BaseResultDto(false, Resource.Notification.AccessDenied);

            item.Active = dto.Active;
            _context.Schools.Update(item);
            _context.SaveChanges();
            return new BaseResultDto(true);
        }

        public async Task<BaseResultDto> UpdateSchoolApproveAsyncDto(SchoolApproveDto dto)
        {
            if (!dto.Approve && string.IsNullOrWhiteSpace(dto.ApprovalValue))
                return new BaseResultDto(false, Resource.Notification.PleaseEnterTheActivationValueReason);

            // مدرسه‌ی جدید مالکش ارائه‌دهنده است و ProviderId ندارد؛ تأیید نباید به نمایندگی وابسته باشد.
            var item = await _context.Schools
                .AsTracking()
                .FirstOrDefaultAsync(s => s.Id == dto.Id && !s.Deleted);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            item.Approve = dto.Approve;
            item.Active = dto.Approve;
            item.ApprovalValue = dto.Approve ? null : dto.ApprovalValue.Trim();
            // مدرسه‌ی تأییدشده خودکار در سایت/اپ نمایش داده می‌شود؛ رد شدن آن را پنهان می‌کند
            item.ShowToSite = dto.Approve;
            await _context.SaveChangesAsync();

            return new BaseResultDto(true);
        }

        // نمایش/عدم‌نمایش مدرسه توی سایت - تا قبل از این متد هیچ راهی برای true شدن
        // ShowToSite وجود نداشت (نه در Insert، نه در Approve)، یعنی مدرسه‌ها حتی بعد از
        // تأیید ادمین هم هیچ‌وقت توی صفحه‌ی اصلی/عمومی سایت نمایش داده نمی‌شدن. الگوی
        // این متد دقیقاً همون چیزیه که Pansion/Store/Assistance از قبل دارن.
        public async Task<BaseResultDto> UpdateSiteVisibilityAsync(long id, bool showToSite)
        {
            var affectedRows = await _context.Schools
                .Where(x => x.Id == id && !x.Deleted)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.ShowToSite, showToSite));

            if (affectedRows == 0)
                return new BaseResultDto(false, Resource.Notification.AccessDenied);

            return new BaseResultDto(true);
        }

        // حذف نرم توسط مالک (ownedSchoolId = همین مدرسه، بعد از بررسی مالکیت در SchoolOwnershipService) یا ادمین (null).
        // ردیف و دوره‌ها پاک نمی‌شوند: رزروها، تسویه‌ها و گزارش مالی می‌مانند؛ مدرسه از فهرست‌ها، جستجو و رزرو جدید حذف می‌شود.
        // تا وقتی ثبت‌نام «باز» (پرداخت‌شده، لغو/تکمیل‌نشده) دارد حذف نمی‌شود.
        public async Task<BaseResultDto> SoftDeleteAsync(long id, long? ownedSchoolId, long actorUserId)
        {
            try
            {
                var item = await _context.Schools.AsNoTracking()
                    .Where(s => s.Id == id && !s.Deleted)
                    .Select(s => new { s.Id, s.ProviderId })
                    .FirstOrDefaultAsync();
                if (item == null)
                    return new BaseResultDto(false, Resource.Notification.NothingFound);
                // مالکیت (فقط مالکِ ارائه‌دهنده/نمایندگی، نه اعضای تیم) در SchoolOwnershipService سنجیده شده است
                if (ownedSchoolId.HasValue && item.Id != ownedSchoolId.Value)
                    return new BaseResultDto(false, Resource.Notification.AccessDenied);

                var paid = (int)SchoolReserveStatusEnum.Paid;
                var started = (int)SchoolReserveStatusEnum.Started;
                var hasOpenReserve = await _context.SchoolReserves.AsNoTracking().AnyAsync(r =>
                    r.SchoolCourse.SchoolId == id && !r.IsCancel && r.IsReserved && (r.StatusId == paid || r.StatusId == started));
                if (hasOpenReserve)
                    return new BaseResultDto(false, Resource.Notification.SchoolDeleteHasOpenReserves);

                var now = DateTime.Now;
                var affected = await _context.Schools
                    .Where(s => s.Id == id && !s.Deleted)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(s => s.Deleted, true)
                        .SetProperty(s => s.DeleteDate, (DateTime?)now)
                        .SetProperty(s => s.DeletedByUserId, (long?)actorUserId)
                        .SetProperty(s => s.Active, false)
                        .SetProperty(s => s.ShowToSite, false)
                        .SetProperty(s => s.Suggested, false));
                return affected == 0
                    ? new BaseResultDto(false, Resource.Notification.NothingFound)
                    : new BaseResultDto(true, Resource.Notification.Success);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Soft-deleting school {SchoolId} failed.", id);
                return new BaseResultDto(false, ExceptionResultHelper.ToClientMessage(ex));
            }
        }

        // بازگردانی (فقط ادمین): مدرسه «غیرفعال و منتشرنشده» برمی‌گردد تا دوباره فعال شود
        public async Task<BaseResultDto> RestoreAsync(long id)
        {
            var affected = await _context.Schools
                .Where(s => s.Id == id && s.Deleted)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.Deleted, false)
                    .SetProperty(s => s.DeleteDate, (DateTime?)null)
                    .SetProperty(s => s.DeletedByUserId, (long?)null));
            return affected == 0
                ? new BaseResultDto(false, Resource.Notification.NothingFound)
                : new BaseResultDto(true, Resource.Notification.Success);
        }

        public async Task<List<SearchSchoolDto>> SearchMinAsync(SearchRequestDto request)
        {
            var predicate = SearchQueryHelper.ContainsAny<Entities.Entities.SchoolField.School>(request.SearchTerms,
                item => item.Name, item => item.Discription, item => item.AddressValue, item => item.City.Name, item => item.State.Name);
            var query = _context.Schools.AsNoTracking().Where(s => s.Active && s.Approve && s.ShowToSite && !s.Deleted);
            return await query.Where(predicate)
                .OrderByDescending(s => s.RateAvg)
                .Take(SearchQueryHelper.CandidateCount(request.SchoolCount))
                .Select(s => new SearchSchoolDto
                {
                    UpdateDate = s.UpdateDate, Id = s.Id,
                    Name = s.Name,
                    ProviderId = s.ProviderId,
                    RateAvg = s.RateAvg,
                    RateCount = s.RateCount,
                    Picture = s.Picture == null ? null : new PictureVDto { UpdateDate = s.Picture.UpdateDate, Id = s.Picture.Id, Url = s.Picture.Url, OrginalName = s.Picture.OrginalName, GuidName = s.Picture.GuidName, Extension = s.Picture.Extension }
                })
                .ToListAsync();
        }
    }
}
