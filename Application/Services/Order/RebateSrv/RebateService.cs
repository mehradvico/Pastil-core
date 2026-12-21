using Application.Common.Dto.Input;
using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Common.Service;
using Application.Services.Order.RebateSrv.Dto;
using Application.Services.Order.RebateSrv.Iface;
using AutoMapper;
using DocumentFormat.OpenXml.Drawing.Charts;
using Entities.Entities;
using Entities.Entities.ServiceCatalogField;
using Entities.Entities.PansionField;
using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Order.RebateSrv
{
    public class RebateService : CommonSrv<Rebate, RebateDto>, IRebateService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;

        public RebateService(IDataBaseContext _context, IMapper mapper) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
        }
        public BaseSearchDto<RebateDto> Search(BaseInputDto baseSearchDto)
        {
            var model = _context.Rebate.Where(s => !s.Deleted && !s.IsAutomatic);
            if (!string.IsNullOrEmpty(baseSearchDto.Q))
            {
                model = model.Where(s => s.Name.Contains(baseSearchDto.Q) || s.CodeValue.Contains(baseSearchDto.Q)).OrderByDescending(s => s.Id);
            }
            return new BaseSearchDto<Rebate, RebateDto>(baseSearchDto, model, mapper);
        }
        public BaseSearchDto<RebateListVDto> SearchByTarget(RebateInputDto input)
        {
            var today = DiscountCalendar.Now.Date;
            var query = _context.Rebate.Where(s => !s.Deleted);
            if (input.TargetType.HasValue)
                query = query.Where(s => s.TargetType == input.TargetType);
            if (input.TargetId.HasValue)
                query = query.Where(s => s.TargetId == input.TargetId);
            if (input.UserId.HasValue)
                query = query.Where(s => s.UserId == input.UserId);
            if (input.IsAutomatic.HasValue)
                query = query.Where(s => s.IsAutomatic == input.IsAutomatic.Value);
            if (!string.IsNullOrWhiteSpace(input.Q))
                query = query.Where(s => s.Name.Contains(input.Q) || s.CodeValue.Contains(input.Q));

            var result = new BaseSearchDto<RebateListVDto>(input) { TotalCount = query.Count() };
            result.List = query.OrderByDescending(s => s.Id)
                .Skip((input.PageIndex - 1) * input.PageSize).Take(input.PageSize)
                .Select(s => new RebateListVDto
                {
                    Id = s.Id,
                    Name = s.Name,
                    CodeValue = s.IsAutomatic ? null : s.CodeValue,
                    PriceValue = s.PriceValue,
                    IsPriceRebate = s.IsPriceRebate,
                    IsAutomatic = s.IsAutomatic,
                    MinCartPrice = s.MinCartPrice,
                    StartDatetime = s.StartDatetime,
                    EndDatetime = s.EndDatetime,
                    Active = s.Active && (!s.IsAutomatic || s.EndDatetime >= today),
                    UseCount = s.UseCount,
                    UsedCount = s.UsedCount,
                    MaxUsePerUser = s.MaxUsePerUser,
                    UserId = s.UserId,
                    UserName = s.User == null ? null : ((s.User.FirstName ?? "") + " " + (s.User.LastName ?? "")).Trim(),
                    UserMobile = s.User == null ? null : s.User.Mobile,
                    TargetType = s.TargetType,
                    TargetId = s.TargetId,
                    ScopeType = s.ScopeType,
                    ScopeId = s.ScopeId,
                    SiteFundedPercent = s.SiteFundedPercent,
                    ProviderFundedPercent = s.ProviderFundedPercent,
                    TypeId = s.TypeId
                }).ToList();
            return result;
        }

        public Task<BaseResultDto<RebateDto>> InsertForStoreAsync(RebateDto dto, long storeId) =>
            InsertForTargetAsync(dto, ClubRewardTargetTypeEnum.Store, storeId);

        public async Task<BaseResultDto<List<RebateScopeOptionDto>>> GetScopeOptionsAsync(ClubRewardTargetTypeEnum type, long id)
        {
            var options = new List<RebateScopeOptionDto>();
            if (type == ClubRewardTargetTypeEnum.Pansion)
            {
                options.Add(new() { ScopeType = VenueRebateScopeEnum.Daycare, Name = "مهد روزانه" });
                options.Add(new() { ScopeType = VenueRebateScopeEnum.Boarding, Name = "اقامت پانسیون" });
            }
            else if (type == ClubRewardTargetTypeEnum.School)
                options.AddRange(await _context.SchoolCourses.AsNoTracking().Where(x => x.SchoolId == id && !x.Deleted)
                    .Select(x => new RebateScopeOptionDto { ScopeType = VenueRebateScopeEnum.Course, ScopeId = x.Id, Name = x.Name }).ToListAsync());
            else if (type == ClubRewardTargetTypeEnum.Clinic)
                options.AddRange(await _context.ClinicServices.AsNoTracking().Where(x => x.ClinicId == id && !x.Deleted)
                    .Select(x => new RebateScopeOptionDto { ScopeType = VenueRebateScopeEnum.Service, ScopeId = x.Id, Name = x.Assistance.Name }).ToListAsync());
            else if (type == ClubRewardTargetTypeEnum.Coach)
                options.AddRange(await _context.CoachServices.AsNoTracking().Where(x => x.CoachId == id && !x.Deleted)
                    .Select(x => new RebateScopeOptionDto { ScopeType = VenueRebateScopeEnum.Service, ScopeId = x.Id, Name = x.Assistance.Name }).ToListAsync());
            else if (type == ClubRewardTargetTypeEnum.Groomer)
                options.AddRange(await _context.GroomerServices.AsNoTracking().Where(x => x.GroomerId == id && !x.Deleted)
                    .Select(x => new RebateScopeOptionDto { ScopeType = VenueRebateScopeEnum.Service, ScopeId = x.Id, Name = x.Assistance.Name }).ToListAsync());
            if (type == ClubRewardTargetTypeEnum.Clinic)
                options.AddRange(await _context.ClinicServices.AsNoTracking().Where(x => x.ClinicId == id && !x.Deleted)
                    .Select(x => new RebateScopeOptionDto { ScopeType = VenueRebateScopeEnum.Specialty, ScopeId = x.AssistanceId, Name = x.Assistance.Name }).Distinct().ToListAsync());
            if (type == ClubRewardTargetTypeEnum.Coach)
                options.AddRange(await _context.CoachServices.AsNoTracking().Where(x => x.CoachId == id && !x.Deleted)
                    .Select(x => new RebateScopeOptionDto { ScopeType = VenueRebateScopeEnum.Specialty, ScopeId = x.AssistanceId, Name = x.Assistance.Name }).Distinct().ToListAsync());
            if (type == ClubRewardTargetTypeEnum.Groomer)
                options.AddRange(await _context.GroomerServices.AsNoTracking().Where(x => x.GroomerId == id && !x.Deleted)
                    .Select(x => new RebateScopeOptionDto { ScopeType = VenueRebateScopeEnum.Specialty, ScopeId = x.AssistanceId, Name = x.Assistance.Name }).Distinct().ToListAsync());

            IQueryable<RebateScopeOptionDto> packages = type switch
            {
                ClubRewardTargetTypeEnum.Clinic => _context.ClinicServicePackages.AsNoTracking()
                    .Where(package => !package.Deleted && !package.ClinicService.Deleted && package.ClinicService.ClinicId == id)
                    .Select(package => new RebateScopeOptionDto
                    {
                        ScopeType = VenueRebateScopeEnum.Package, ScopeId = package.Id,
                        Name = package.Name, ServiceName = package.ClinicService.Assistance.Name
                    }),
                ClubRewardTargetTypeEnum.Coach => _context.CoachServicePackages.AsNoTracking()
                    .Where(package => !package.Deleted && !package.CoachService.Deleted && package.CoachService.CoachId == id)
                    .Select(package => new RebateScopeOptionDto
                    {
                        ScopeType = VenueRebateScopeEnum.Package, ScopeId = package.Id,
                        Name = package.Name, ServiceName = package.CoachService.Assistance.Name
                    }),
                ClubRewardTargetTypeEnum.Groomer => _context.GroomerServicePackages.AsNoTracking()
                    .Where(package => !package.Deleted && !package.GroomerService.Deleted && package.GroomerService.GroomerId == id)
                    .Select(package => new RebateScopeOptionDto
                    {
                        ScopeType = VenueRebateScopeEnum.Package, ScopeId = package.Id,
                        Name = package.Name, ServiceName = package.GroomerService.Assistance.Name
                    }),
                _ => null
            };
            if (packages != null)
                options.AddRange(await packages.OrderBy(package => package.ServiceName).ThenBy(package => package.Name)
                    .ThenBy(package => package.ScopeId).ToListAsync());
            return new BaseResultDto<List<RebateScopeOptionDto>>(true, options);
        }

        public async Task<BaseResultDto<RebateDto>> InsertForTargetAsync(RebateDto dto, ClubRewardTargetTypeEnum targetType, long targetId)
        {
            string typeLabel = targetType switch
            {
                ClubRewardTargetTypeEnum.Store => RebateTypeLabels.Cart,
                ClubRewardTargetTypeEnum.Coach => RebateTypeLabels.CoachReserve,
                ClubRewardTargetTypeEnum.Clinic => RebateTypeLabels.ClinicReserve,
                ClubRewardTargetTypeEnum.Groomer => RebateTypeLabels.GroomerReserve,
                ClubRewardTargetTypeEnum.Pansion => RebateTypeLabels.PansionReserve,
                ClubRewardTargetTypeEnum.School => RebateTypeLabels.SchoolReserve,
                _ => null
            };
            if (typeLabel == null)
                return new BaseResultDto<RebateDto>(isSuccess: false, val: Resource.Notification.InvalidData, data: dto);
            var exists = targetType switch
            {
                ClubRewardTargetTypeEnum.Store => await _context.Stores.AsNoTracking().AnyAsync(s => s.Id == targetId && !s.Deleted),
                ClubRewardTargetTypeEnum.Coach => await _context.Coaches.AsNoTracking().AnyAsync(s => s.Id == targetId && !s.Deleted),
                ClubRewardTargetTypeEnum.Clinic => await _context.Clinics.AsNoTracking().AnyAsync(s => s.Id == targetId && !s.Deleted),
                ClubRewardTargetTypeEnum.Groomer => await _context.Groomers.AsNoTracking().AnyAsync(s => s.Id == targetId && !s.Deleted),
                ClubRewardTargetTypeEnum.Pansion => await _context.Pansions.AsNoTracking().AnyAsync(s => s.Id == targetId && !s.Deleted),
                ClubRewardTargetTypeEnum.School => await _context.Schools.AsNoTracking().AnyAsync(s => s.Id == targetId && !s.Deleted),
                _ => false
            };
            var typeId = await _context.Codes.AsNoTracking()
                .Where(s => s.Label == typeLabel).Select(s => (long?)s.Id).FirstOrDefaultAsync();
            if (!exists || !typeId.HasValue)
                return new BaseResultDto<RebateDto>(isSuccess: false, val: Resource.Notification.InvalidData, data: dto);

            dto.Id = 0;
            dto.TypeId = typeId.Value;
            dto.TargetType = targetType;
            dto.TargetId = targetId;
            dto.ProductId = null;
            dto.ClubRewardId = null;
            if (targetType is ClubRewardTargetTypeEnum.Coach or ClubRewardTargetTypeEnum.Clinic or
                ClubRewardTargetTypeEnum.Groomer or ClubRewardTargetTypeEnum.Pansion or ClubRewardTargetTypeEnum.School)
            {
                dto.SiteFundedPercent ??= 0m;
                dto.ProviderFundedPercent ??= 100m;
            }
            else
            {
                dto.SiteFundedPercent = null;
                dto.ProviderFundedPercent = null;
            }
            return await InsertAsyncDto(dto);
        }

        private async Task<bool> IsOwnedScopeAsync(ClubRewardTargetTypeEnum venue, long venueId, VenueRebateScopeEnum? scope, long? scopeId)
        {
            if (scope == null) return scopeId == null;
            if (scope is VenueRebateScopeEnum.Daycare or VenueRebateScopeEnum.Boarding)
                return venue == ClubRewardTargetTypeEnum.Pansion && scopeId == null;
            if (scopeId is null or <= 0) return false;
            return (venue, scope) switch
            {
                (ClubRewardTargetTypeEnum.Clinic, VenueRebateScopeEnum.Service) => await _context.ClinicServices.AsNoTracking().AnyAsync(x => x.Id == scopeId && x.ClinicId == venueId && !x.Deleted),
                (ClubRewardTargetTypeEnum.Coach, VenueRebateScopeEnum.Service) => await _context.CoachServices.AsNoTracking().AnyAsync(x => x.Id == scopeId && x.CoachId == venueId && !x.Deleted),
                (ClubRewardTargetTypeEnum.Groomer, VenueRebateScopeEnum.Service) => await _context.GroomerServices.AsNoTracking().AnyAsync(x => x.Id == scopeId && x.GroomerId == venueId && !x.Deleted),
                (ClubRewardTargetTypeEnum.Clinic, VenueRebateScopeEnum.Specialty) => await _context.ClinicServices.AsNoTracking().AnyAsync(x => x.ClinicId == venueId && x.AssistanceId == scopeId && !x.Deleted),
                (ClubRewardTargetTypeEnum.Coach, VenueRebateScopeEnum.Specialty) => await _context.CoachServices.AsNoTracking().AnyAsync(x => x.CoachId == venueId && x.AssistanceId == scopeId && !x.Deleted),
                (ClubRewardTargetTypeEnum.Groomer, VenueRebateScopeEnum.Specialty) => await _context.GroomerServices.AsNoTracking().AnyAsync(x => x.GroomerId == venueId && x.AssistanceId == scopeId && !x.Deleted),
                (ClubRewardTargetTypeEnum.Clinic, VenueRebateScopeEnum.Package) => await _context.ClinicServicePackages.AsNoTracking()
                    .AnyAsync(package => package.Id == scopeId && !package.Deleted && !package.ClinicService.Deleted && package.ClinicService.ClinicId == venueId),
                (ClubRewardTargetTypeEnum.Coach, VenueRebateScopeEnum.Package) => await _context.CoachServicePackages.AsNoTracking()
                    .AnyAsync(package => package.Id == scopeId && !package.Deleted && !package.CoachService.Deleted && package.CoachService.CoachId == venueId),
                (ClubRewardTargetTypeEnum.Groomer, VenueRebateScopeEnum.Package) => await _context.GroomerServicePackages.AsNoTracking()
                    .AnyAsync(package => package.Id == scopeId && !package.Deleted && !package.GroomerService.Deleted && package.GroomerService.GroomerId == venueId),
                (ClubRewardTargetTypeEnum.School, VenueRebateScopeEnum.Course) => await _context.SchoolCourses.AsNoTracking().AnyAsync(x => x.Id == scopeId && x.SchoolId == venueId && !x.Deleted),
                _ => false
            };
        }

        internal static bool MatchesScope(Rebate rebate, long? serviceId = null, long? specialtyId = null,
            long? courseId = null, bool? daycare = null, long? packageId = null) =>
            rebate.ScopeType switch
            {
                null => true,
                VenueRebateScopeEnum.Service => serviceId.HasValue && rebate.ScopeId == serviceId,
                VenueRebateScopeEnum.Specialty => specialtyId.HasValue && rebate.ScopeId == specialtyId,
                VenueRebateScopeEnum.Package => packageId is > 0 && rebate.ScopeId == packageId,
                VenueRebateScopeEnum.Course => courseId.HasValue && rebate.ScopeId == courseId,
                VenueRebateScopeEnum.Daycare => daycare == true,
                VenueRebateScopeEnum.Boarding => daycare == false,
                _ => false
            };

        public async Task<BaseResultDto> SetActiveAsync(long id, bool active, long? storeId = null)
        {
            var item = await _context.Rebate.AsTracking().FirstOrDefaultAsync(s => s.Id == id && !s.Deleted);
            if (item == null || !BelongsToStore(item, storeId))
                return new BaseResultDto(false, Resource.Notification.ResourceNotFind);
            if (active && item.IsAutomatic && item.EndDatetime < DiscountCalendar.Now.Date)
                return new BaseResultDto(false, Resource.Notification.TheDateNotCorrect);
            item.Active = active;
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        public async Task DeactivateExpiredAutomaticAsync()
        {
            var today = DiscountCalendar.Now.Date;
            await _context.Rebate.Where(rebate => rebate.IsAutomatic && rebate.Active && !rebate.Deleted && rebate.EndDatetime < today)
                .ExecuteUpdateAsync(update => update.SetProperty(rebate => rebate.Active, false));
        }

        public async Task<BaseResultDto> DeleteForStoreAsync(long id, long? storeId)
        {
            var item = await _context.Rebate.AsTracking().FirstOrDefaultAsync(s => s.Id == id && !s.Deleted);
            if (item == null || !BelongsToStore(item, storeId))
                return new BaseResultDto(false, Resource.Notification.ResourceNotFind);
            item.Deleted = true;
            item.Active = false;
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        private static bool BelongsToStore(Rebate rebate, long? storeId) =>
            !storeId.HasValue ||
            (rebate.TargetType == ClubRewardTargetTypeEnum.Store && rebate.TargetId == storeId.Value);

        public override async Task<BaseResultDto<RebateDto>> InsertAsyncDto(RebateDto dto)
        {
            try
            {
                if (dto.IsAutomatic)
                {
                    if (!VenueServiceDiscounts.SupportsAutomaticScope(dto.ScopeType) || dto.ScopeId is not > 0)
                        return new BaseResultDto<RebateDto>(false, "برای تخفیف خودکار، یک خدمت یا پکیج مشخص انتخاب کنید.", nameof(dto.ScopeId), dto);
                    if (!VenueServiceDiscounts.IsVenue(dto.TargetType) || dto.UserId.HasValue || dto.ProductId.HasValue || dto.ClubRewardId.HasValue)
                        return new BaseResultDto<RebateDto>(false, Resource.Notification.InvalidData, dto);
                    dto.CodeValue = $"auto-{Guid.NewGuid():N}";
                    dto.UseCount = dto.MaxUsePerUser = int.MaxValue;
                }
                var modelCheker = ModelHelper<RebateDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                {
                    return modelCheker;
                }
                else
                {
                    var justNow = dto.IsAutomatic ? DiscountCalendar.Now.Date : DateTime.Today;
                    if (string.IsNullOrEmpty(dto.Name))
                    {
                        return new BaseResultDto<RebateDto>(isSuccess: false, val1: Resource.Notification.PleaseEnterTheName, val2: nameof(dto.Name), data: dto);
                    }
                    if (!double.IsFinite(dto.PriceValue) || dto.PriceValue < 1 ||
                        !double.IsFinite(dto.MinCartPrice) || dto.MinCartPrice < 0)
                    {
                        return new BaseResultDto<RebateDto>(isSuccess: false, val1: Resource.Notification.TheEnteredNumberNotCorrect, val2: nameof(dto.PriceValue), data: dto);

                    }
                    if (dto.UseCount < 1 || dto.MaxUsePerUser < 1 || dto.MaxUsePerUser > dto.UseCount)
                    {
                        return new BaseResultDto<RebateDto>(
                            false,
                            Resource.Notification.TheEnteredNumberNotCorrect,
                            nameof(dto.MaxUsePerUser),
                            dto);
                    }
                    if (!VenueFundedRebateRules.ValidPercents(dto.SiteFundedPercent, dto.ProviderFundedPercent))
                        return new BaseResultDto<RebateDto>(false, Resource.Notification.InvalidData, dto);
                    dto.CodeValue = dto.CodeValue?.Replace(" ", "").Trim().ToLower();
                    if (string.IsNullOrWhiteSpace(dto.CodeValue))
                        return new BaseResultDto<RebateDto>(false, Resource.Notification.InvalidData, nameof(dto.CodeValue), dto);
                    if (!CodeIsUnique(dto.CodeValue))
                    {
                        return new BaseResultDto<RebateDto>(isSuccess: false, val1: Resource.Notification.TheCodeIsDuplicate, val2: nameof(dto.CodeValue), data: dto);
                    }
                    if (dto.IsPriceRebate == false)
                    {
                        if (dto.PriceValue > 99)
                        {
                            return new BaseResultDto<RebateDto>(isSuccess: false, val1: Resource.Notification.ThePercentageRangeNotCorrect, val2: nameof(dto.PriceValue), data: dto);

                        }
                    }
                    else
                    {

                        if (dto.PriceValue + 1000 > dto.MinCartPrice)
                        {
                            return new BaseResultDto<RebateDto>(isSuccess: false, val1: string.Format(Resource.Pattern.RebateMinCartPrice, (dto.PriceValue + 1000).ToCurency()), val2: nameof(dto.MinCartPrice), data: dto);


                        }
                    }
                    if (dto.TargetType.HasValue)
                    {
                        var typeLabel = _context.Codes.Where(s => s.Id == dto.TypeId).Select(s => s.Label).FirstOrDefault();
                        if ((dto.TargetType != ClubRewardTargetTypeEnum.Global && !dto.TargetId.HasValue) ||
                            !TargetMatchesType(dto.TargetType.Value, typeLabel))
                        {
                            return new BaseResultDto<RebateDto>(isSuccess: false, val1: Resource.Notification.InvalidData, val2: nameof(dto.TargetId), data: dto);
                        }
                    }
                    else
                    {
                        dto.TargetId = null;
                    }
                    if ((dto.ScopeType.HasValue || dto.ScopeId.HasValue) &&
                        (!dto.TargetType.HasValue || !dto.TargetId.HasValue ||
                         !await IsOwnedScopeAsync(dto.TargetType.Value, dto.TargetId.Value, dto.ScopeType, dto.ScopeId)))
                        return new BaseResultDto<RebateDto>(false, "خدمت، پکیج یا دوره متعلق به این مرکز نیست.", nameof(dto.ScopeId), dto);
                    dto.StartDatetime = dto.StartDatetime.Date;
                    dto.EndDatetime = dto.EndDatetime.Date;
                    if (dto.StartDatetime < justNow || dto.EndDatetime < justNow || dto.StartDatetime > dto.EndDatetime)
                    {
                        return new BaseResultDto<RebateDto>(isSuccess: false, val1: Resource.Notification.TheDateNotCorrect, val2: nameof(dto.StartDatetime), data: dto);
                    }

                    var item = mapper.Map<Rebate>(dto);
                    await _context.Rebate.AddAsync(item);

                    await _context.SaveChangesAsync();
                    return new BaseResultDto<RebateDto>(true, mapper.Map<RebateDto>(item));
                }

            }
            catch (Exception ex)
            {
                new InvalidOperationException($"Could not create a rebate for {dto.TargetType} {dto.TargetId} (automatic: {dto.IsAutomatic}).", ex)
                    .ToClientMessage();
                return new BaseResultDto<RebateDto>(false, "ذخیرهٔ تخفیف انجام نشد. دوباره تلاش کنید.", dto);
            }

        }

        public BaseResultDto<RebateVDto> GetRebateByCodeAsync(Cart cart, string code)
        {
            DateTime justNow = DateTime.Now.Date;
            double basePrice = cart.Price;
            var rebate = GetRebateByCodeValue(code);

            var commonCheck = ValidateRebateCommon(
                rebate: rebate,
                typeLabel: RebateTypeLabels.Cart,
                justNow: justNow,
                userId: cart.UserId,
                rebateUserId: rebate?.UserId,
                basePrice: basePrice
            );

            if (!commonCheck.IsSuccess)
                return commonCheck;

            if (!IsClubTargetValid(rebate, cart))
                return new BaseResultDto<RebateVDto>(false, Resource.Notification.NotPossibleUseRebateCode, null);

            if (rebate.ProductId.HasValue)
            {
                var productTotal = _context.CartItems
                    .Where(s => s.CartStore.CartId == cart.Id && s.ProductItem.ProductId == rebate.ProductId)
                    .Select(s => (double?)(s.ProductItem.Price * s.Count))
                    .Sum();

                if (productTotal.HasValue && productTotal.Value > 0)
                {
                    basePrice = productTotal.Value;
                }
                else
                {
                    return new BaseResultDto<RebateVDto>(false, Resource.Notification.NotPossibleUseRebateCode, null);
                }
            }

            var rebateDto = mapper.Map<RebateVDto>(rebate);
            rebateDto.FinalPrice = ApplyClubMaximum(rebate, rebateDto.IsPriceRebate
                ? rebateDto.PriceValue
                : Math.Round(basePrice * (rebateDto.PriceValue / 100)));

            return new BaseResultDto<RebateVDto>(true, Resource.Notification.Success, rebateDto);
        }


        bool CodeIsUnique(string codeValue)
        {
            var item = GetRebateByCodeValue(codeValue);
            if (item == null)
                return true;
            return false;
        }
        Rebate GetRebateByCodeValue(string CodeValue)
        {
            var normalizedCode = CodeValue?.Replace(" ", "").Trim().ToLower();
            return _context.Rebate.Include(x => x.Type)
                .Include(x => x.ClubCoupon)
                    .ThenInclude(x => x.RewardRedemption)
                        .ThenInclude(x => x.RewardTemplate)
                            .ThenInclude(x => x.Targets)
                .FirstOrDefault(x => !x.Deleted && x.CodeValue == normalizedCode);
        }

        private BaseResultDto<RebateVDto> ValidateRebateCommon(Rebate rebate, string typeLabel, DateTime justNow, long? userId, long? rebateUserId, double basePrice)
        {
            if (rebate == null || rebate.IsAutomatic || !rebate.Active || rebate.Deleted)
            {
                return new BaseResultDto<RebateVDto>(false, Resource.Notification.NothingFound, null);
            }
            if (rebate.ClubCoupon != null &&
                (rebate.ClubCoupon.Used || rebate.ClubCoupon.ExpiresAt <= DateTimeOffset.UtcNow))
            {
                return new BaseResultDto<RebateVDto>(false, Resource.Notification.ThisDiscountCodeExpired, null);
            }
            if (!string.Equals(rebate.Type?.Label, typeLabel, StringComparison.Ordinal))
            {
                return new BaseResultDto<RebateVDto>(false, Resource.Notification.NothingFound, null);
            }
            if (rebateUserId.HasValue && rebateUserId != userId)
            {
                return new BaseResultDto<RebateVDto>(false, Resource.Notification.NothingFound, null);
            }
            if (rebate.StartDatetime.Date > justNow)
            {
                return new BaseResultDto<RebateVDto>(false, Resource.Notification.TheTimeUseCodeNotArrived, null);
            }
            if (rebate.EndDatetime.Date < justNow)
            {
                return new BaseResultDto<RebateVDto>(false, Resource.Notification.ThisDiscountCodeExpired, null);
            }
            if (rebate.UsedCount >= rebate.UseCount)
            {
                return new BaseResultDto<RebateVDto>(false, Resource.Notification.TheLimitUsesDiscountCodeReached, null);
            }
            if (userId.HasValue)
            {
                var userUsage = _context.UserRebates.FirstOrDefault(x => x.UserId == userId.Value && x.RebateId == rebate.Id);

                if (userUsage != null && userUsage.UsageCount >= rebate.MaxUsePerUser)
                {
                    return new BaseResultDto<RebateVDto>(false, Resource.Notification.TheLimitUsesDiscountCodeReached, null);
                }
            }

            if (rebate.IsPriceRebate && rebate.MinCartPrice > basePrice)
            {
                return new BaseResultDto<RebateVDto>(
                    false,
                    string.Format(Resource.Pattern.RebateMinCartPrice, rebate.MinCartPrice.ToCurency()),
                    null
                );
            }
            return new BaseResultDto<RebateVDto>(true, Resource.Notification.Success, null);
        }

        public BaseResultDto<RebateVDto> GetRebateByCodeAsync(Cargo cargo, string Code)
        {
            DateTime justNow = DateTime.Now.Date;
            double basePrice = cargo.Price;
            var rebate = GetRebateByCodeValue(Code);

            var commonCheck = ValidateRebateCommon(
                rebate: rebate,
                typeLabel: RebateTypeLabels.Cargo,
                justNow: justNow,
                userId: cargo.UserPet.UserId,
                rebateUserId: rebate?.UserId,
                basePrice: basePrice
            );

            if (!commonCheck.IsSuccess)
                return commonCheck;

            var rebateDto = mapper.Map<RebateVDto>(rebate);
            rebateDto.FinalPrice = ApplyClubMaximum(rebate, rebateDto.IsPriceRebate
                ? rebateDto.PriceValue
                : Math.Round(basePrice * (rebateDto.PriceValue / 100)));

            return new BaseResultDto<RebateVDto>(true, Resource.Notification.Success, rebateDto);
        }



        public BaseResultDto<RebateVDto> GetRebateByCodeAsync(Trip trip, string Code)
        {
            DateTime justNow = DateTime.Now.Date;
            double basePrice = trip.Price;
            var rebate = GetRebateByCodeValue(Code);

            var commonCheck = ValidateRebateCommon(
                rebate: rebate,
                typeLabel: RebateTypeLabels.Trip,
                justNow: justNow,
                userId: trip.UserId,
                rebateUserId: rebate?.UserId,
                basePrice: basePrice
            );

            if (!commonCheck.IsSuccess)
                return commonCheck;

            var rebateDto = mapper.Map<RebateVDto>(rebate);
            rebateDto.FinalPrice = ApplyClubMaximum(rebate, rebateDto.IsPriceRebate
                ? rebateDto.PriceValue
                : Math.Round(basePrice * (rebateDto.PriceValue / 100)));

            return new BaseResultDto<RebateVDto>(true, Resource.Notification.Success, rebateDto);
        }

        public BaseResultDto<RebateVDto> GetRebateByCodeAsync(PansionReserve pansion, string Code)
        {
            DateTime justNow = DateTime.Now.Date;
            double basePrice = pansion.Price;
            var rebate = GetRebateByCodeValue(Code);

            var commonCheck = ValidateRebateCommon(
                rebate: rebate,
                typeLabel: RebateTypeLabels.PansionReserve,
                justNow: justNow,
                userId: pansion.BookerId,
                rebateUserId: rebate?.UserId,
                basePrice: basePrice
            );

            if (!commonCheck.IsSuccess)
                return commonCheck;

            if (!IsClubTargetValid(rebate, pansion) || !MatchesScope(rebate, daycare: pansion.SchoolCreateDate.HasValue))
                return new BaseResultDto<RebateVDto>(false, Resource.Notification.NotPossibleUseRebateCode, null);

            var rebateDto = mapper.Map<RebateVDto>(rebate);
            rebateDto.FinalPrice = ApplyClubMaximum(rebate, rebateDto.IsPriceRebate
                ? rebateDto.PriceValue
                : Math.Round(basePrice * (rebateDto.PriceValue / 100)));

            return new BaseResultDto<RebateVDto>(true, Resource.Notification.Success, rebateDto);
        }

        public BaseResultDto<RebateVDto> GetRebateByCodeAsync(Entities.Entities.GroomerField.GroomerReserve reserve, long assistanceId, string code) =>
            GetVenueRebate(code, RebateTypeLabels.GroomerReserve, ClubRewardTargetTypeEnum.Groomer, reserve.GroomerId,
                reserve.BookerId, reserve.OnlineAmount, reserve.GroomerServiceId, assistanceId, () => new VenueServiceDiscounts(_context).Lines(reserve));

        public BaseResultDto<RebateVDto> GetRebateByCodeAsync(Entities.Entities.ClinicField.ClinicReserve reserve, long assistanceId, string code) =>
            GetVenueRebate(code, RebateTypeLabels.ClinicReserve, ClubRewardTargetTypeEnum.Clinic, reserve.ClinicId,
                reserve.BookerId, reserve.OnlineAmount, reserve.ClinicServiceId, assistanceId, () => new VenueServiceDiscounts(_context).Lines(reserve));

        public BaseResultDto<RebateVDto> GetRebateByCodeAsync(Entities.Entities.CoachField.CoachReserve reserve, long assistanceId, string code) =>
            GetVenueRebate(code, RebateTypeLabels.CoachReserve, ClubRewardTargetTypeEnum.Coach, reserve.CoachId,
                reserve.BookerId, reserve.OnlineAmount, reserve.CoachServiceId, assistanceId, () => new VenueServiceDiscounts(_context).Lines(reserve));

        private BaseResultDto<RebateVDto> GetVenueRebate(string code, string typeLabel, ClubRewardTargetTypeEnum venueType,
            long venueId, long bookerId, double onlineAmount, long primaryServiceId, long assistanceId,
            Func<IReadOnlyList<VenueServiceDiscounts.Line>> loadLines)
        {
            var rebate = GetRebateByCodeValue(code);
            var lines = VenueServiceDiscounts.IsScoped(rebate) ? loadLines() : null;
            var basePrice = lines == null ? onlineAmount : VenueServiceDiscounts.EligibleAmount(rebate, lines);
            var commonCheck = ValidateRebateCommon(rebate, typeLabel, DateTime.Today, bookerId, rebate?.UserId,
                lines != null && basePrice <= 0 ? onlineAmount : basePrice);
            if (!commonCheck.IsSuccess)
                return commonCheck;

            var targets = TargetsOf(rebate);
            var targetOk = targets == null || targets.Count == 0 || targets.Any(item =>
                item.TargetType == ClubRewardTargetTypeEnum.Global ||
                item.TargetType == venueType && item.TargetId == venueId ||
                item.TargetType == ClubRewardTargetTypeEnum.Assistance && item.TargetId == assistanceId);
            if (!targetOk || (lines == null
                ? !MatchesScope(rebate, primaryServiceId, assistanceId)
                : !VenueFundedRebateRules.IsFundedBy(rebate, venueType, venueId) || basePrice <= 0))
                return new BaseResultDto<RebateVDto>(false, Resource.Notification.NotPossibleUseRebateCode, null);

            var amount = lines == null
                ? VenueServiceDiscounts.Amount(rebate, basePrice)
                : VenueServiceDiscounts.ScopedAmount(rebate, lines);
            if (lines != null && amount <= 0)
                return new BaseResultDto<RebateVDto>(false, Resource.Notification.NotPossibleUseRebateCode, null);
            var rebateDto = mapper.Map<RebateVDto>(rebate);
            rebateDto.FinalPrice = amount;
            return new BaseResultDto<RebateVDto>(true, Resource.Notification.Success, rebateDto);
        }

        public BaseResultDto<RebateVDto> GetRebateByCodeAsync(double basePrice, long userId, string typeLabel, string code, long? targetId = null, long? courseId = null)
        {
            var rebate = GetRebateByCodeValue(code);
            var commonCheck = ValidateRebateCommon(
                rebate,
                typeLabel,
                DateTime.Now.Date,
                userId,
                rebate?.UserId,
                basePrice);
            if (!commonCheck.IsSuccess)
                return commonCheck;
            if (!IsClubTargetValid(rebate, typeLabel, targetId) || !MatchesScope(rebate, courseId: courseId))
                return new BaseResultDto<RebateVDto>(false, Resource.Notification.NotPossibleUseRebateCode, null);

            var rebateDto = mapper.Map<RebateVDto>(rebate);
            rebateDto.FinalPrice = ApplyClubMaximum(rebate, rebateDto.IsPriceRebate
                ? rebateDto.PriceValue
                : Math.Round(basePrice * (rebateDto.PriceValue / 100)));
            return new BaseResultDto<RebateVDto>(true, Resource.Notification.Success, rebateDto);
        }
        private void UpdateUsageStatistics(Rebate rebate, long userId)
        {
            if (rebate == null) return;
            rebate.UsedCount++;
            _context.Rebate.Update(rebate);

            var userUsage = _context.UserRebates.FirstOrDefault(x => x.UserId == userId && x.RebateId == rebate.Id);
            if (userUsage == null)
            {
                _context.UserRebates.Add(new UserRebate
                {
                    UserId = userId,
                    RebateId = rebate.Id,
                    UsageCount = 1
                });
            }
            else
            {
                userUsage.UsageCount++;
                _context.UserRebates.Update(userUsage);
            }

            _context.SaveChanges();
        }

        internal static ICollection<ClubRewardTarget> TargetsOf(Rebate rebate) =>
            rebate?.TargetType is { } type
                ? new[] { new ClubRewardTarget { TargetType = type, TargetId = rebate.TargetId } }
                : rebate?.ClubCoupon?.RewardRedemption?.RewardTemplate?.Targets;

        public static bool TargetMatchesType(ClubRewardTargetTypeEnum target, string typeLabel) => target switch
        {
            ClubRewardTargetTypeEnum.Global => true,
            ClubRewardTargetTypeEnum.Store or ClubRewardTargetTypeEnum.Product or ClubRewardTargetTypeEnum.ProductCategory or ClubRewardTargetTypeEnum.City => typeLabel == RebateTypeLabels.Cart,
            ClubRewardTargetTypeEnum.Coach => typeLabel == RebateTypeLabels.CoachReserve,
            ClubRewardTargetTypeEnum.Clinic => typeLabel == RebateTypeLabels.ClinicReserve,
            ClubRewardTargetTypeEnum.Groomer => typeLabel == RebateTypeLabels.GroomerReserve,
            ClubRewardTargetTypeEnum.Pansion => typeLabel == RebateTypeLabels.PansionReserve,
            ClubRewardTargetTypeEnum.School => typeLabel == RebateTypeLabels.SchoolReserve,
            ClubRewardTargetTypeEnum.Assistance => typeLabel is RebateTypeLabels.CoachReserve or RebateTypeLabels.ClinicReserve or RebateTypeLabels.GroomerReserve,
            ClubRewardTargetTypeEnum.PastilAIPlan => typeLabel == RebateTypeLabels.PastilAI,
            _ => false
        };

        internal static double ApplyClubMaximum(Rebate rebate, double calculatedValue)
        {
            var maximum = rebate?.ClubCoupon?.RewardRedemption?.RewardTemplate?.MaximumBenefitValue;
            return maximum.HasValue
                ? Math.Min(calculatedValue, decimal.ToDouble(maximum.Value))
                : calculatedValue;
        }

        public static bool IsClubTargetValid(Rebate rebate, Cart cart)
        {
            var targets = TargetsOf(rebate);
            if (targets == null || targets.Count == 0 ||
                targets.Any(item => item.TargetType == ClubRewardTargetTypeEnum.Global))
                return true;

            var activeStore = cart.CartStores?.FirstOrDefault(item => item.Active);
            if (activeStore == null)
                return false;
            return targets.Any(target => target.TargetType switch
            {
                ClubRewardTargetTypeEnum.Store => target.TargetId == activeStore.StoreId,
                ClubRewardTargetTypeEnum.Product => activeStore.CartItems.Any(item => item.ProductItem.ProductId == target.TargetId),
                ClubRewardTargetTypeEnum.ProductCategory => activeStore.CartItems.Any(item => item.ProductItem.Product.CategoryId == target.TargetId),
                ClubRewardTargetTypeEnum.City => cart.Address?.CityId == target.TargetId,
                _ => false
            });
        }



        private static bool IsClubTargetValid(Rebate rebate, PansionReserve reserve)
        {
            var targets = TargetsOf(rebate);
            return targets == null || targets.Count == 0 ||
                targets.Any(item => item.TargetType == ClubRewardTargetTypeEnum.Global ||
                    item.TargetType == ClubRewardTargetTypeEnum.Pansion && item.TargetId == reserve.PansionId);
        }

        private static bool IsClubTargetValid(Rebate rebate, string typeLabel, long? targetId)
        {
            var targets = TargetsOf(rebate);
            if (targets == null || targets.Count == 0 || targets.Any(item => item.TargetType == ClubRewardTargetTypeEnum.Global))
                return true;
            if (typeLabel == RebateTypeLabels.SchoolReserve)
                return targetId.HasValue && targets.Any(target =>
                    target.TargetType == ClubRewardTargetTypeEnum.School && target.TargetId == targetId);
            if (typeLabel != RebateTypeLabels.PastilAI)
                return true;
            return typeLabel == RebateTypeLabels.PastilAI && targetId.HasValue &&
                targets.Any(item => item.TargetType == ClubRewardTargetTypeEnum.PastilAIPlan && item.TargetId == targetId);
        }

        public void IncreaseUseCount(ProductOrder order)
        {
            if (order.Rebate != null)
            {
                UpdateUsageStatistics(order.Rebate, order.UserId);
                CompleteClubCoupon(order.Rebate.Id, order.RebatePrice, order.Id, null);
            }
        }



        public void IncreaseUseCount(Cargo cargo)
        {
            if (cargo.Rebate != null)
                UpdateUsageStatistics(cargo.Rebate, cargo.UserPet.UserId);
        }

        public void IncreaseUseCount(Trip trip)
        {
            if (trip.Rebate != null)
            {
                UpdateUsageStatistics(trip.Rebate, trip.UserId);
                CompleteClubCoupon(trip.Rebate.Id, trip.RebatePrice, null, trip.Id);
            }
        }



        public void IncreaseUseCount(PansionReserve pansion)
        {
            if (pansion.Rebate != null)
            {
                UpdateUsageStatistics(pansion.Rebate, pansion.BookerId);
                CompleteClubCoupon(pansion.Rebate.Id, pansion.RebatePrice, null, pansion.Id);
            }
        }

        public void IncreaseUseCount(Entities.Entities.GroomerField.GroomerReserve groomerReserve)
        {
            if (groomerReserve.Rebate != null)
            {
                UpdateUsageStatistics(groomerReserve.Rebate, groomerReserve.BookerId);
                CompleteClubCoupon(groomerReserve.Rebate.Id, groomerReserve.RebatePrice, null, groomerReserve.Id);
            }
        }

        public void IncreaseUseCount(Entities.Entities.ClinicField.ClinicReserve clinicReserve)
        {
            if (clinicReserve.Rebate != null)
            {
                UpdateUsageStatistics(clinicReserve.Rebate, clinicReserve.BookerId);
                CompleteClubCoupon(clinicReserve.Rebate.Id, clinicReserve.RebatePrice, null, clinicReserve.Id);
            }
        }
        public void IncreaseUseCount(Entities.Entities.CoachField.CoachReserve coachReserve)
        {
            if (coachReserve.Rebate != null)
            {
                UpdateUsageStatistics(coachReserve.Rebate, coachReserve.BookerId);
                CompleteClubCoupon(coachReserve.Rebate.Id, coachReserve.RebatePrice, null, coachReserve.Id);
            }
        }

        public void IncreaseUseCount(Rebate rebate, long userId, double fundedValue = 0)
        {
            UpdateUsageStatistics(rebate, userId);
            CompleteClubCoupon(rebate?.Id, fundedValue, null, null);
        }

        private void CompleteClubCoupon(long? rebateId, double fundedValue, string orderId, long? reservationId)
        {
            if (!rebateId.HasValue)
                return;
            var coupon = _context.ClubCoupons.AsTracking()
                .Include(item => item.RewardRedemption)
                    .ThenInclude(item => item.RewardTemplate)
                .FirstOrDefault(item => item.RebateId == rebateId.Value && !item.Used);
            if (coupon == null)
                return;

            coupon.Used = true;
            coupon.UsedDate = DateTimeOffset.UtcNow;
            coupon.OrderId = orderId;
            coupon.ReservationId = reservationId;
            var target = _context.ClubRewardTargets.AsNoTracking()
                .FirstOrDefault(item => item.RewardTemplateId == coupon.RewardRedemption.RewardTemplateId &&
                    item.TargetType != ClubRewardTargetTypeEnum.Global);
            _context.ClubRewardCostTransactions.Add(new ClubRewardCostTransaction
            {
                RewardRedemptionId = coupon.RewardRedemptionId,
                UserId = coupon.UserId,
                BusinessType = target?.TargetType ?? ClubRewardTargetTypeEnum.Global,
                BusinessId = target?.TargetId,
                RewardType = coupon.RewardRedemption.RewardTemplate.RewardType,
                GrossValue = Convert.ToDecimal(fundedValue),
                PastilFundedValue = Convert.ToDecimal(fundedValue),
                OrderId = orderId,
                ReservationId = reservationId,
                CreateDate = DateTime.UtcNow
            });
            _context.SaveChanges();
        }
    }
}
