using Application.Common.Dto.Result;
using Application.Services.ReservationCancellationSrv;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Common.Interface;
using Application.Common.Service;
using Application.Services.CommonSrv.PushNotificationSrv;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Order.PaymentSrv;
using Application.Services.Order.RebateSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Application.Services.SchoolSrvs.SchoolCourseSrv;
using Application.Services.SchoolSrvs.SchoolReserveSrv.Dto;
using Application.Services.SchoolSrvs.SchoolReserveSrv.Iface;
using Application.Services.Setting.NoticeSrv;
using Application.Services.Setting.NoticeSrv.Iface;
using AutoMapper;
using Entities.Entities.SchoolField;
using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.SchoolSrvs.SchoolReserveSrv
{
    public class SchoolReserveService : CommonSrv<SchoolReserve, SchoolReserveDto>, ISchoolReserveService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly ICurrentUserHelper _currentUser;
        private readonly IPushNotificationService _pushNotificationService;
        private readonly IRebateService _rebateService;
        private readonly IWalletService _walletService;
        private readonly ILogger<SchoolReserveService> _logger;
        private readonly INoticeEventService _notices;
        private readonly Application.Services.PastilClubSrvs.PointEventSrv.Iface.IClubPointIntegrationService _clubPoints;

        public SchoolReserveService(
            IDataBaseContext _context,
            IMapper mapper,
            ICurrentUserHelper currentUser,
            IPushNotificationService pushNotificationService,
            IRebateService rebateService,
            IWalletService walletService,
            ILogger<SchoolReserveService> logger,
            Application.Services.TripSrv.TripSrv.Iface.ITripService tripService,
            Application.Services.PastilClubSrvs.PointEventSrv.Iface.IClubPointIntegrationService clubPoints,
            INoticeEventService notices = null) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            this._currentUser = currentUser;
            this._pushNotificationService = pushNotificationService;
            this._rebateService = rebateService;
            this._walletService = walletService;
            this._logger = logger;
            this._tripService = tripService;
            _clubPoints = clubPoints;
            _notices = notices;
        }
        private readonly Application.Services.TripSrv.TripSrv.Iface.ITripService _tripService;

        // null یعنی ظرفیت نامحدود
        public async Task<int?> GetRemainingCapacityAsync(long schoolCourseId)
        {
            var course = await _context.SchoolCourses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == schoolCourseId);
            if (course == null) return 0;
            if (!course.Capacity.HasValue) return null;
            var taken = await SchoolCourseRules.SeatTakers(_context.SchoolReserves.Where(r => r.SchoolCourseId == schoolCourseId), DateTime.Now).CountAsync();
            return Math.Max(course.Capacity.Value - taken, 0);
        }

        public async Task<BaseResultDto<SchoolReserveVDto>> FindAsyncVDto(long id)
        {
            var item = await _context.SchoolReserves
                .Include(r => r.SchoolCourse).ThenInclude(c => c.Pet)
                .Include(r => r.SchoolCourse).ThenInclude(c => c.PetBreed)
                .Include(r => r.SchoolCourse).ThenInclude(c => c.SchoolCourseSessions.Where(s => !s.Deleted).OrderBy(s => s.SessionDate).ThenBy(s => s.StartTime))
                .Include(r => r.SchoolCourse).ThenInclude(c => c.School)
                .Include(r => r.UserPet)
                .Include(r => r.Booker)
                .FirstOrDefaultAsync(r => r.Id == id);
            if (item != null)
            {
                var vdto = mapper.Map<SchoolReserveVDto>(item);
                var trips = await Application.Services.TripSrv.TripSrv.LinkedPetResanTripHelper.ForSchoolReservesAsync(_context, new[] { vdto.Id });
                vdto.PetResanTrip = trips.TryGetValue(vdto.Id, out var trip) ? trip : null;
                vdto.TotalPrice = vdto.PaymentPrice + (vdto.PetResanTrip?.PaymentPrice > 0 ? vdto.PetResanTrip.PaymentPrice : vdto.PetResanTrip?.Price ?? 0);
                return new BaseResultDto<SchoolReserveVDto>(true, vdto);
            }
            return new BaseResultDto<SchoolReserveVDto>(false, mapper.Map<SchoolReserveVDto>(item));
        }

        public SchoolReserveSearchDto Search(SchoolReserveInputDto baseSearchDto)
        {
            var model = _context.SchoolReserves
                .Include(r => r.SchoolCourse).ThenInclude(c => c.School)
                .Include(r => r.Booker)
                .Include(r => r.UserPet)
                .AsQueryable();

            if (baseSearchDto.BookerId.HasValue)
                model = model.Where(r => r.BookerId == baseSearchDto.BookerId.Value);
            if (baseSearchDto.SchoolCourseId.HasValue)
                model = model.Where(r => r.SchoolCourseId == baseSearchDto.SchoolCourseId.Value);
            if (baseSearchDto.SchoolId.HasValue)
                model = model.Where(r => r.SchoolCourse.SchoolId == baseSearchDto.SchoolId.Value);
            if (baseSearchDto.ProviderId.HasValue)
                model = model.Where(r => r.SchoolCourse.School.ProviderId == baseSearchDto.ProviderId.Value);
            if (baseSearchDto.OwnerUserId.HasValue)
                model = model.Where(r => ((r.SchoolCourse.School.Provider != null && r.SchoolCourse.School.Provider.UserId == baseSearchDto.OwnerUserId.Value && !r.SchoolCourse.School.Provider.Deleted) ));
            if (baseSearchDto.StatusId.HasValue)
                model = model.Where(r => r.StatusId == baseSearchDto.StatusId.Value);

            model = baseSearchDto.SortBy switch
            {
                Common.Enumerable.SortEnum.Old => model.OrderBy(r => r.Id),
                _ => model.OrderByDescending(r => r.Id),
            };

            return new SchoolReserveSearchDto(baseSearchDto, model, mapper);
        }

        // ثبت‌نام پت در یک دوره - ظرفیت داخل یک تراکنش Serializable چک می‌شود تا در صورت
        // درخواست هم‌زمان چند کاربر برای آخرین جای خالی، رزرو اضافه بر ظرفیت ثبت نشود.
        public override async Task<BaseResultDto<SchoolReserveDto>> InsertAsyncDto(SchoolReserveDto dto)
        {
            if (dto == null)
                return new BaseResultDto<SchoolReserveDto>(false, Resource.Notification.InvalidData, dto);

            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                if (await Application.Services.ReserveDebtSrv.ReserveDebtRules.IsLockedAsync(_context, dto.BookerId, DateTime.Now))
                    return new BaseResultDto<SchoolReserveDto>(false, Resource.Notification.UnpaidDebtLocked, dto);

                var course = await _context.SchoolCourses.Include(c => c.School)
                    .FirstOrDefaultAsync(c => c.Id == dto.SchoolCourseId && !c.Deleted && c.Active && !c.School.Deleted);
                if (course == null)
                {
                    return new BaseResultDto<SchoolReserveDto>(false, Resource.Notification.NothingFound, dto);
                }

                var ownedPet = await _context.UserPets.AnyAsync(p => p.Id == dto.UserPetId && p.UserId == dto.BookerId);
                if (!ownedPet)
                {
                    return new BaseResultDto<SchoolReserveDto>(false, Resource.Notification.InvalidData, dto);
                }

                // پیش‌نیاز: همین پت باید دوره‌ی پیش‌نیاز را «کامل‌شده» داشته باشد
                if (course.PrerequisiteCourseId.HasValue)
                {
                    var complete = (int)SchoolReserveStatusEnum.Complete;
                    var passed = await _context.SchoolReserves.AsNoTracking().AnyAsync(r =>
                        r.SchoolCourseId == course.PrerequisiteCourseId.Value && r.UserPetId == dto.UserPetId
                        && r.IsReserved && !r.IsCancel && r.StatusId == complete);
                    if (!passed)
                        return new BaseResultDto<SchoolReserveDto>(false, Resource.Notification.SchoolCoursePrerequisiteRequired, dto);
                }

                var enrollment = await SchoolCourseRules.EnrollmentAsync(_context, course.Id, VenueBookingDates.TehranNow());

                var existing = await _context.SchoolReserves.AsTracking().FirstOrDefaultAsync(r =>
                    r.SchoolCourseId == dto.SchoolCourseId && r.UserPetId == dto.UserPetId && !r.IsCancel);
                if (existing != null)
                {
                    if (existing.IsReserved || existing.BookerId != dto.BookerId)
                    {
                        return new BaseResultDto<SchoolReserveDto>(
                            false, Resource.Notification.PaymentReserveAlreadyPaid, mapper.Map<SchoolReserveDto>(existing),
                            (int)ResultCodeEnum.PaymentAlreadyPaid);
                    }

                    if (!enrollment.Open)
                        return new BaseResultDto<SchoolReserveDto>(false, Resource.Notification.SchoolCourseRegistrationClosed, dto);

                    // اگر نگه‌داشتنِ جای این ثبت‌نام تمام شده، تلاش دوباره فقط وقتی ممکن است که هنوز جایی خالی باشد
                    if (course.Capacity.HasValue)
                    {
                        var othersTaking = await SchoolCourseRules.SeatTakers(
                            _context.SchoolReserves.Where(r => r.SchoolCourseId == dto.SchoolCourseId && r.Id != existing.Id), DateTime.Now).CountAsync();
                        if (othersTaking >= course.Capacity.Value)
                            return new BaseResultDto<SchoolReserveDto>(false, Resource.Notification.SchoolCourseCapacityFull, dto);
                    }

                    // ثبت‌نامِ پرداخت‌نشده‌ی قبلی (کاربر از درگاه برگشت یا اصلاً به درگاه نرسید): به‌جای «قبلاً رزرو شده»
                    // همان ثبت‌نام برای پرداخت دوباره برمی‌گردد. تلاش‌های درگاهِ رهاشده کنار گذاشته می‌شوند و مبلغ مثل یک
                    // ثبت‌نام تازه از قیمت فعلی دوره شروع می‌شود (صفحه‌ی نهایی‌سازی کیف پول/تخفیف را دوباره اعمال می‌کند).
                    var retryState = await PaymentAttemptRules.ReleaseForRetryAsync(
                        _context, PaymentCallbackTypeEnum.SchoolReserve.ToString(), existing.Id.ToString());
                    if (retryState == PaymentAttemptRules.TargetState.Paid)
                    {
                        return new BaseResultDto<SchoolReserveDto>(
                            false, Resource.Notification.PaymentReserveAlreadyPaid, mapper.Map<SchoolReserveDto>(existing),
                            (int)ResultCodeEnum.PaymentAlreadyPaid);
                    }
                    if (retryState == PaymentAttemptRules.TargetState.Verifying)
                    {
                        return new BaseResultDto<SchoolReserveDto>(false, Resource.Notification.PaymentPreviousAttemptVerifying, dto);
                    }

                    existing.Price = enrollment.Price;
                    existing.PaymentPrice = enrollment.Price;
                    existing.RebateId = null;
                    existing.RebatePrice = 0;
                    existing.FromWallet = false;
                    existing.WalletPrice = 0;
                    existing.CreateDate = DateTime.Now; // جای دوره دوباره برای UnpaidSeatHold نگه داشته می‌شود
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                    return new BaseResultDto<SchoolReserveDto>(true, mapper.Map<SchoolReserveDto>(existing));
                }

                // بعد از شروع جلسه‌ی اول فقط طبق LateEnrollmentMode (بسته / قیمت کامل / قیمت نسبی)
                if (!enrollment.Open)
                    return new BaseResultDto<SchoolReserveDto>(false, Resource.Notification.SchoolCourseRegistrationClosed, dto);

                if (course.Capacity.HasValue)
                {
                    var takenCount = await SchoolCourseRules.SeatTakers(_context.SchoolReserves.Where(r => r.SchoolCourseId == dto.SchoolCourseId), DateTime.Now).CountAsync();
                    if (takenCount >= course.Capacity.Value)
                    {
                        return new BaseResultDto<SchoolReserveDto>(false, Resource.Notification.SchoolCourseCapacityFull, dto);
                    }
                }

                var item = mapper.Map<SchoolReserve>(dto);
                item.OwnerDecision = SchoolReserveRules.AcceptanceNotRequired;
                item.OwnerDecisionDate = null;
                // تخفیف از بدنه پذیرفته نمی‌شود (RebatePrice منفی + حذف کد، مبلغ را پایین می‌آورد)؛ فقط SetRebateCode
                item.RebateId = null;
                item.RebatePrice = 0;
                item.Price = enrollment.Price;
                item.PaymentPrice = enrollment.Price;
                item.FromWallet = false;
                item.WalletPrice = 0;
                item.IsCancel = false;
                item.IsReserved = false;
                item.CreateDate = DateTime.Now;
                item.StatusId = (int)SchoolReserveStatusEnum.Registered;
                item.ReserveCode = PaymentCodeGenerator.Create(
                    PaymentCallbackTypeEnum.SchoolReserve,
                    item.CreateDate,
                    await _context.GetNextBusinessCodeNumberAsync());

                await _context.SchoolReserves.AddAsync(item);
                // ثبت‌نام کرد: از لیست انتظار همین دوره بیرون می‌آید
                await _context.SchoolCourseWaitlists
                    .Where(w => w.SchoolCourseId == dto.SchoolCourseId && w.UserPetId == dto.UserPetId && !w.Deleted)
                    .ExecuteUpdateAsync(x => x.SetProperty(w => w.Deleted, true));
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return new BaseResultDto<SchoolReserveDto>(true, mapper.Map<SchoolReserveDto>(item));
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Enrolling pet {UserPetId} in school course {SchoolCourseId} failed.", dto.UserPetId, dto.SchoolCourseId);
                return new BaseResultDto<SchoolReserveDto>(false, Resource.Notification.Unsuccess, dto);
            }
        }

        // این متد همیشه از داخل PaymentService.ApplyAndMapPaymentAsync صدا زده می‌شود که خودش از
        // قبل یک تراکنش Serializable باز کرده - باز کردن یک تراکنش تو در تو روی همان DbContext
        // در حالت تست (پرداخت آنی درون همان درخواست) خطا می‌داد، پس فقط وقتی تراکنش فعالی از
        // بیرون نیامده، خودمان یکی باز می‌کنیم.
        public async Task<BaseResultDto> SchoolReservePaymentCallback(long? reserveId, bool fromWallet = false)
        {
            if (_context.CurrentTransaction != null)
                return await SchoolReservePaymentCallbackCoreAsync(reserveId, fromWallet);

            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            var result = await SchoolReservePaymentCallbackCoreAsync(reserveId, fromWallet);
            if (result.IsSuccess)
                await transaction.CommitAsync();
            else
                await transaction.RollbackAsync();
            return result;
        }

        private async Task<BaseResultDto> SchoolReservePaymentCallbackCoreAsync(long? reserveId, bool fromWallet)
        {
            try
            {
                var reserve = await _context.SchoolReserves.Include(r => r.SchoolCourse).ThenInclude(c => c.School).Include(r => r.Booker).Include(r => r.Rebate)
                    .AsTracking().FirstOrDefaultAsync(r => r.Id == reserveId);
                if (reserve == null)
                    return new BaseResultDto(false, Resource.Notification.NothingFound);
                if (reserve.IsReserved)
                    return new BaseResultDto(true);
                if (reserve.IsCancel)
                    return new BaseResultDto(false, Resource.Notification.InvalidData);

                var clubCommission = VenueCommission.Resolve(reserve.SchoolCourse.CommissionPercent, reserve.SchoolCourse.School?.CommissionPercent ?? 0);
                await _clubPoints.CapturePaymentAsync(reserve.BookerId, ClubPointSourceTypeEnum.SchoolReservation, reserve.Id.ToString(),
                    reserve.Price, Application.Services.PastilClubSrvs.LoyaltySrv.ClubPaymentAmounts.Commission(reserve.Price, clubCommission),
                    Application.Services.PastilClubSrvs.LoyaltySrv.ClubPaymentAmounts.PastilCoupon(reserve.Rebate, reserve.RebatePrice), reserve.PaymentPrice);

                if (fromWallet && reserve.FromWallet && reserve.WalletPrice > 0)
                {
                    var walletItem = new WalletDto()
                    {
                        Painding = false,
                        Amount = reserve.WalletPrice,
                        UserId = reserve.Booker.Id,
                        SchoolReserveId = reserve.Id
                    };
                    var walletResult = await _walletService.InsertUpdateSchoolReserveAsync(walletItem, true);
                    if (!walletResult.IsSuccess)
                        return new BaseResultDto(false);
                }
                if (reserve.Rebate != null)
                {
                    _rebateService.IncreaseUseCount(reserve.Rebate, reserve.BookerId, reserve.RebatePrice);
                }

                reserve.IsReserved = true;
                reserve.StatusId = (int)SchoolReserveStatusEnum.Paid;

                if (reserve.SchoolCourse != null)
                {
                    var commissionPercent = Application.Common.Helpers.VenueCommission.Resolve(reserve.SchoolCourse.CommissionPercent, reserve.SchoolCourse.School?.CommissionPercent ?? 0);
                    var funded = VenueFundedRebateRules.IsFundedBy(reserve.Rebate, ClubRewardTargetTypeEnum.School, reserve.SchoolCourse.SchoolId);
                    var commissionBase = funded ? reserve.Price : reserve.PaymentPrice;
                    var siteShare = (double)((decimal)commissionBase * commissionPercent / 100m);
                    (reserve.ProviderShare, reserve.SiteShare) = funded
                        ? VenueFundedRebateRules.Split(reserve.Price, reserve.RebatePrice, siteShare, VenueFundedRebateRules.SitePercent(reserve.Rebate))
                        : (reserve.PaymentPrice - siteShare, siteShare);
                }

                await _context.SaveChangesAsync();

                await Application.Services.Setting.SmsSrv.AdminRegistrationSms.QueueReservationAsync(
                    _context, _logger, Application.Common.Enumerable.Message.MessageTypeEnum.AdminNewSchoolReserve, reserve.Id);
                var bookerName = $"{reserve.Booker.FirstName} {reserve.Booker.LastName}".Trim();
                var schoolName = reserve.SchoolCourse.School.Name;
                await ReservationAdminPush.SendAsync(_context, _pushNotificationService, _logger,
                    PushTypeEnum.PushRegisterReserveAdmin, reserve.Id, reserve.SchoolCourse.Name, bookerName, schoolName);
                await VenueReserveAdminNotice.CreateAsync(_notices, _logger, "School", reserve.Id, reserve.BookerId, bookerName, schoolName);

                return new BaseResultDto(true, Resource.Notification.Success);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "School reserve payment callback failed for reserve {ReserveId}.", reserveId);
                return new BaseResultDto(false);
            }
        }

        public async Task<BaseResultDto> SetRebateCodeAsyncDto(SchoolReserveRebateCodeDto dto)
        {
            var item = await _context.SchoolReserves.AsTracking().FirstOrDefaultAsync(s =>
                s.Id == dto.Id &&
                s.BookerId == _currentUser.CurrentUser.UserId &&
                s.StatusId == (int)SchoolReserveStatusEnum.Registered);

            if (item == null)
            {
                return new BaseResultDto<SchoolReserveRebateCodeDto>(false, Resource.Notification.NothingFound, dto);
            }
            if (string.IsNullOrEmpty(dto.RebateCode))
            {
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.Unsuccess);
            }
            var financialLock = await GuardFinancialChangeAsync(item.Id);
            if (financialLock != null)
                return financialLock;

            // پایه‌ی تخفیف همان Price سرور (قیمت دوره) است، نه PaymentPrice + RebatePrice
            var originalPrice = item.Price;
            var schoolId = await _context.SchoolCourses.AsNoTracking()
                .Where(course => course.Id == item.SchoolCourseId).Select(course => course.SchoolId).FirstAsync();
            var rebate = _rebateService.GetRebateByCodeAsync(originalPrice, item.BookerId, RebateTypeLabels.SchoolReserve, dto.RebateCode, schoolId, item.SchoolCourseId);
            if (rebate.IsSuccess)
            {
                if (rebate.Data.TargetType == ClubRewardTargetTypeEnum.School && rebate.Data.TargetId == schoolId)
                {
                    var commission = await _context.SchoolCourses.AsNoTracking()
                        .Where(course => course.Id == item.SchoolCourseId)
                        .Select(course => new { course.CommissionPercent, SchoolCommission = course.School.CommissionPercent })
                        .FirstAsync();
                    var percent = VenueCommission.Resolve(commission.CommissionPercent, commission.SchoolCommission);
                    var siteShare = (double)((decimal)originalPrice * percent / 100m);
                    if (!VenueFundedRebateRules.CanFund(originalPrice, rebate.Data.FinalPrice, siteShare, rebate.Data.SiteFundedPercent ?? 0m))
                        return new BaseResultDto(false, Resource.Notification.NotPossibleUseRebateCode);
                }
                item.RebateId = rebate.Data.Id;
                item.RebatePrice = rebate.Data.FinalPrice;
                item.PaymentPrice = originalPrice - item.RebatePrice;
                if (item.PaymentPrice < 0)
                {
                    item.PaymentPrice = 0;
                }
                if (item.WalletPrice != 0)
                {
                    item.WalletPrice = item.PaymentPrice;
                }
                _context.SchoolReserves.Update(item);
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
            var item = await _context.SchoolReserves.AsTracking().FirstOrDefaultAsync(s =>
                s.Id == id && s.BookerId == _currentUser.CurrentUser.UserId && !s.IsReserved);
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
            if (item.WalletPrice != 0)
            {
                item.WalletPrice = item.PaymentPrice;
            }
            _context.SchoolReserves.Update(item);
            await _context.SaveChangesAsync();
            return new BaseResultDto(isSuccess: true, val: Resource.Notification.Success);
        }

        public async Task<BaseResultDto> SetWalletAsyncDto(SchoolReserveWalletDto dto)
        {
            var item = await _context.SchoolReserves.Include(s => s.Booker).AsTracking().FirstOrDefaultAsync(s =>
                s.Id == dto.Id && s.BookerId == _currentUser.CurrentUser.UserId);
            if (item == null)
            {
                return new BaseResultDto<SchoolReserveWalletDto>(false, Resource.Notification.NothingFound, dto);
            }
            var financialLock = await GuardFinancialChangeAsync(item.Id);
            if (financialLock != null)
                return financialLock;
            if (item.IsReserved)
            {
                return new BaseResultDto<SchoolReserveWalletDto>(false, Resource.Notification.ThisReserveIsPaid, dto);
            }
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
            _context.SchoolReserves.Update(item);
            await _context.SaveChangesAsync();
            return new BaseResultDto(isSuccess: true, val: Resource.Notification.Success);
        }

        // تغییر کیف پول/تخفیف توسط خود کاربر: تلاش درگاهِ رهاشده (برگشت بدون پرداخت / نرسیدن به درگاه) دیگر قفل نمی‌کند و
        // کنار گذاشته می‌شود؛ فقط پرداخت موفق («قبلاً پرداخت شده») یا callbackِ در حال verify جلوی تغییر مبلغ را می‌گیرد.
        private Task<BaseResultDto> GuardFinancialChangeAsync(long reserveId)
        {
            return Application.Services.Order.PaymentSrv.PaymentAttemptRules.GuardUserRetryAsync(
                _context, PaymentCallbackTypeEnum.SchoolReserve.ToString(), reserveId.ToString(),
                Resource.Notification.PaymentReserveAlreadyPaid);
        }

        public async Task<BaseResultDto> UpdateCancelDto(SchoolReserveCancelDto dto, CancellationApproval approval = null)
        {
            await using var transaction = dto.IsCancel && _context.CurrentTransaction == null
                ? await _context.BeginTransactionAsync(IsolationLevel.Serializable)
                : null;
            if (dto.IsCancel)
                await _context.AcquireTransactionLockAsync($"reserve-edit:school:{dto.Id}");
            if (approval != null)
            {
                var result = await ReservationCancellationCases.PrepareApprovalAsync(_context, "school", dto.Id, approval, default);
                if (result != null) return result;
            }
            var model = await _context.SchoolReserves.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id && s.IsReserved);
            if (model == null)
                return new BaseResultDto(false, Resource.Notification.InvalidData);
            if (dto.IsCancel)
                await _context.Entry(model).ReloadAsync();

            var isAdmin = _currentUser.CurrentUser.RoleEnum == RoleEnum.Admin.ToString() ||
                await _context.Roles
                    .Where(r => r.Id == _currentUser.CurrentUser.RoleId)
                    .SelectMany(r => r.Permissions)
                    .AnyAsync(p => !p.Deleted && p.Area == "Admin");
            var isOwner = model.BookerId == _currentUser.CurrentUser.UserId;

            if (!isAdmin && !isOwner)
                return new BaseResultDto(false, Resource.Notification.AccessDenied);

            if (!dto.IsCancel)
            {
                await _context.SaveChangesAsync();
                return new BaseResultDto(true);
            }

            if (string.IsNullOrWhiteSpace(dto.CancelDetail))
                return new BaseResultDto(false, Resource.Notification.PleaseEnterCancelDetail);
            if (model.IsCancel)
                return new BaseResultDto(false, Resource.Notification.InvalidData);
            var effectiveStart = model.ScheduledAt;
            if (!effectiveStart.HasValue)
            {
                var starts = await SchoolCourseRules.SessionStartsAsync(_context, model.SchoolCourseId);
                if (starts.Count > 0) effectiveStart = starts.Min();
            }
            var now = DateTime.Now;
            var pendingAcceptance = model.OwnerDecision == SchoolReserveRules.PendingAcceptance;
            if (!isAdmin && (model.StatusId != (int)SchoolReserveStatusEnum.Paid ||
                (!pendingAcceptance && effectiveStart <= now) ||
                (pendingAcceptance && (model.DoneDate.HasValue || model.Permitted || model.FinalCommissionApplied ||
                    await _context.SchoolAttendances.AnyAsync(a => a.SchoolReserveId == model.Id && a.Present) ||
                    await _context.SchoolProgresses.AnyAsync(p => p.SchoolReserveId == model.Id)))))
                return new BaseResultDto(false, Resource.Notification.YouCanNotCancelThisReservation);

            // سیاست لغو دوره: کاربر طبق فاصله تا جلسه‌ی اول درصدی پس می‌گیرد؛ لغو ادمین همیشه ۱۰۰٪
            var refundPercent = 100;
            if (!isAdmin && !pendingAcceptance)
            {
                var policy = await _context.SchoolCourses.AsNoTracking().Where(c => c.Id == model.SchoolCourseId)
                    .Select(c => new { c.FullRefundHoursBeforeStart, c.LateCancelRefundPercent }).FirstAsync();
                refundPercent = SchoolCourseRules.RefundPercent(effectiveStart, now,
                    policy.FullRefundHoursBeforeStart, policy.LateCancelRefundPercent);
            }
            var paid = await new Application.Services.ReservationTransferSrv.TransferSettlementService(_context)
                .CancellationBaseAsync("school", model.Id, model.PaymentPrice, refundPercent == 100);
            var refundAmount = Math.Round(paid * refundPercent / 100.0);

            model.IsCancel = true;
            model.CancelDetail = dto.CancelDetail;
            model.CancelDate = DateTime.Now;
            model.StatusId = (int)SchoolReserveStatusEnum.Cancelled;
            if (approval == null)
                await ReservationCancellationCases.CloseForCancellationAsync(_context, "school", model.Id);
            // سهم‌ها فقط وقتی تغییر می‌کنند که هنوز در تسویه‌ای پرداخت نشده باشند؛ برگشت جزئی ⇒ سهم‌ها به نسبت مبلغ نگه‌داشته‌شده
            // (ثبت‌نام لغوشده با سهم مثبت همچنان در تسویه‌ی مدرسه می‌آید — SettlementSources)
            if (!model.Permitted)
            {
                var keptRatio = model.PaymentPrice > 0 ? Math.Max(0, paid - refundAmount) / model.PaymentPrice : 0;
                model.SiteShare = Math.Round(model.SiteShare * keptRatio);
                model.ProviderShare = Math.Round(model.ProviderShare * keptRatio);
            }
            await _context.SaveChangesAsync();

            if (!await RefundAsync(model, refundAmount, effectiveStart))
                return new BaseResultDto(false, Resource.Notification.SchoolReserveRefundFailed);

            await _clubPoints.SchoolReserveReversedAsync(model.BookerId, model.Id);
            if (transaction != null)
                await transaction.CommitAsync();

            await _tripService.CancelLinkedTripForSchoolReserveAsync(model.Id);
            // یک جا خالی شد: به لیست انتظار خبر می‌دهیم (خطا لغو را برنمی‌گرداند)
            try { await Application.Services.SchoolSrvs.SchoolWaitlistSrv.SchoolWaitlistNotifier.NotifySeatOpenAsync(_context, _pushNotificationService, model.SchoolCourseId, DateTime.Now); }
            catch (Exception ex) { _logger.LogError(ex, "Waitlist notify failed for school course {CourseId}.", model.SchoolCourseId); }
            return new BaseResultDto(true, refundAmount > 0 ? "رزرو لغو شد و درخواست بازپرداخت برای بررسی ادمین ثبت شد." : Resource.Notification.Success);
        }

        // درخواست بازپرداخت کل/بخشی طبق سیاست لغو؛ واریز کیف پول فقط پس از تأیید ادمین انجام می‌شود.
        private async Task<bool> RefundAsync(SchoolReserve reserve, double amount, DateTime? dueAt)
        {
            var elapsed = dueAt.HasValue ? Math.Max(0, (DateTime.Now - dueAt.Value).TotalMinutes) : 0;
            var reason = $"درخواست بازپرداخت لغو ثبت‌نام مدرسه؛ علت: {reserve.CancelDetail}؛ دقیقه پس از زمان رزرو: {elapsed:N0}";
            return await new Application.Services.ReservationReviewSrv.ReservationRefundService(_context).QueueAsync(
                "school", reserve.Id, reserve.BookerId, amount, SchoolReserveRules.RefundLedgerName(reserve.Id), reason, dueAt);
        }

        // مدرسه‌ی صاحب دوره می‌تواند ثبت‌نام «پرداخت‌شده» و لغو‌نشده‌ی خودش را «کامل‌شده» کند؛ تغییرات دیگر فقط ادمین
        public async Task<BaseResultDto> CompleteByProviderAsync(long id, long ownedSchoolId, Application.Services.ReserveCompleteSrv.ReserveCompleteDto completion = null, long? actorUserId = null)
        {
            var belongs = await _context.SchoolReserves.AnyAsync(r => r.Id == id && r.SchoolCourse.SchoolId == ownedSchoolId);
            if (!belongs) return new BaseResultDto(false, Resource.Notification.AccessDenied);
            var completed = await new Application.Services.ReserveCompleteSrv.StaySchoolReserveCompletion(_context)
                .CompleteAsync("school", id, actorUserId, completion);
            var done = completed.IsSuccess ? 1 : 0;
            if (!completed.IsSuccess) return completed;
            if (done != 0)
            {
                var bookerId = await _context.SchoolReserves.Where(s => s.Id == id).Select(s => s.BookerId).SingleAsync();
                await _clubPoints.SchoolReserveCompletedAsync(bookerId, id);
            }
            return done == 0 ? new BaseResultDto(false, Resource.Notification.NothingFound) : new BaseResultDto(true);
        }

        public async Task<BaseResultDto> ApproveTransferAsync(long id, long userId, CancellationToken ct)
        {
            await using var tx = await _context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await ReservationCancellationCases.LockAsync(_context, "school", id, ct);
            var school = await new Application.Services.SchoolSrvs.SchoolOwnershipSrv.SchoolOwnershipService(_context)
                .SchoolOfReserveAsync(id, userId);
            if (!school.HasValue) return new(false, Resource.Notification.NothingFound);
            var reserve = await _context.SchoolReserves.AsTracking().SingleAsync(r => r.Id == id, ct);
            if (!reserve.IsReserved || reserve.IsCancel) return new(false, Resource.Notification.InvalidData);
            if (reserve.OwnerDecision == SchoolReserveRules.Accepted) return new(true, "تأیید مدرسه قبلاً ثبت شده است.");
            if (reserve.OwnerDecision != SchoolReserveRules.PendingAcceptance || reserve.StatusId != (int)SchoolReserveStatusEnum.Paid ||
                reserve.DoneDate.HasValue || reserve.Permitted)
                return new(false, "این ثبت‌نام در انتظار تأیید مدرسه نیست.");
            if (await ReservationCancellationCases.Open(_context, "school", id).AnyAsync(ct))
                return new(false, "درخواست لغو این ثبت‌نام در انتظار بررسی مدیر است.");
            var now = DateTime.Now;
            reserve.OwnerDecision = SchoolReserveRules.Accepted;
            reserve.OwnerDecisionDate = now;
            await _context.SaveChangesAsync(ct);
            await _pushNotificationService.SendPushAsync("PushSchoolTransferAccepted", reserve.BookerId,
                token1: reserve.ReserveCode ?? id.ToString(), token2: id.ToString(), sendDate: now);
            await tx.CommitAsync(ct);
            return new(true, "ثبت‌نام منتقل‌شده توسط مدرسه تأیید شد.");
        }

        // شروع دوره را ارائه‌دهنده ثبت می‌کند، چون دوره‌ی حضوری تاریخ ثبت‌شده ندارد
        public async Task<BaseResultDto> StartByProviderAsync(long id, long ownedSchoolId)
        {
            await using var tx = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await ReservationCancellationCases.LockAsync(_context, "school", id);
            var currentSchool = await new Application.Services.SchoolSrvs.SchoolOwnershipSrv.SchoolOwnershipService(_context)
                .SchoolOfReserveAsync(id, _currentUser.CurrentUser.UserId);
            if (currentSchool != ownedSchoolId)
                return new(false, Resource.Notification.NothingFound);
            var paid = (int)SchoolReserveStatusEnum.Paid;
            var done = await _context.SchoolReserves.WithServiceAccess()
                .Where(s => s.Id == id && s.IsReserved && !s.IsCancel && s.StatusId == paid && s.SchoolCourse.SchoolId == ownedSchoolId)
                .ExecuteUpdateAsync(x => x.SetProperty(r => r.StatusId, (int)SchoolReserveStatusEnum.Started));
            await tx.CommitAsync();
            return done == 0 ? new BaseResultDto(false, Resource.Notification.NothingFound) : new BaseResultDto(true);
        }

        public async Task<BaseResultDto> UpdateStatusDto(SchoolReserveStatusDto dto)
        {
            var model = await _context.SchoolReserves.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id && s.IsReserved);
            if (model == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            if (model.StatusId == (int)SchoolReserveStatusEnum.Complete || model.DoneDate.HasValue)
                return new BaseResultDto(false, Resource.Notification.ThisReserveIsCompleted);
            if (dto.StatusId == (int)SchoolReserveStatusEnum.Complete)
                return await CompleteByProviderAsync(model.Id,
                    await _context.SchoolCourses.Where(c => c.Id == model.SchoolCourseId).Select(c => c.SchoolId).FirstAsync(), dto.Completion);
            await using var statusTransaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await _context.AcquireTransactionLockAsync($"reserve-edit:school:{model.Id}");
            await _context.Entry(model).ReloadAsync();
            if (model.DoneDate.HasValue || model.StatusId == (int)SchoolReserveStatusEnum.Complete || model.IsCancel)
                return new BaseResultDto(false, Resource.Notification.ThisReserveIsCompleted);
            if (model.OwnerDecision == SchoolReserveRules.PendingAcceptance && dto.StatusId == (int)SchoolReserveStatusEnum.Started)
                return new(false, SchoolReserveRules.AwaitingAcceptance);
            model.StatusId = dto.StatusId;
            await _context.SaveChangesAsync();
            await statusTransaction.CommitAsync();
            if (model.StatusId == (int)SchoolReserveStatusEnum.Complete && !model.IsCancel)
                await _clubPoints.SchoolReserveCompletedAsync(model.BookerId, model.Id);
            return new BaseResultDto(true);
        }

        public async Task SendClassStartingPushesAsync(CancellationToken cancellationToken)
        {
            var now = DateTime.Now;
            var windowEnd = now.AddMinutes(10);

            // فقط جلسات دوره‌های زنده (Live) که در ۱۰ دقیقه‌ی آینده شروع می‌شوند و هنوز پوششان نرفته.
            var dueSessions = await _context.SchoolCourseSessions
                .Include(s => s.SchoolCourse)
                .AsTracking()
                .Where(s =>
                    !s.Deleted &&
                    s.Active &&
                    s.StartingPushSentDate == null &&
                    s.SchoolCourse.CourseTypeId != (int)SchoolCourseTypeEnum.Video &&
                    s.SessionDate.Date == now.Date)
                .ToListAsync(cancellationToken);

            foreach (var session in dueSessions)
            {
                if (!TimeSpan.TryParse(session.StartTime, out var startTime))
                    continue;

                var sessionStart = session.SessionDate.Date + startTime;
                if (sessionStart < now || sessionStart > windowEnd)
                    continue;

                var enrolledBookerIds = await _context.SchoolReserves.WithServiceAccess()
                    .Where(r => r.SchoolCourseId == session.SchoolCourseId && r.IsReserved && !r.IsCancel)
                    .Select(r => r.BookerId)
                    .Distinct()
                    .ToListAsync(cancellationToken);

                foreach (var bookerId in enrolledBookerIds)
                {
                    try
                    {
                        await _pushNotificationService.SendPushAsync(
                            PushTypeEnum.PushSchoolClassStarting,
                            bookerId,
                            token1: session.SchoolCourse.Name,
                            token2: session.Id.ToString());
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send class-starting push for session {SessionId} to booker {BookerId}.", session.Id, bookerId);
                    }
                }

                session.StartingPushSentDate = now;
            }

            if (dueSessions.Count > 0)
                await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
