using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Common.Service;
using Application.Services.Accounting.UserPetSrv.Dto;
using Application.Services.Accounting.UserPetSrv.Iface;
using Application.Services.Accounting.UserSrv;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.PastilClubSrvs.PetProfileSrv.Iface;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Accounting.UserPetSrv
{
    public partial class UserPetService : CommonSrv<UserPet, UserPetDto>, IUserPetService
    {
        private static readonly TimeZoneInfo TehranTimeZone = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IClubPetProfileCompletionService _profileCompletionService;
        private readonly IClubPointIntegrationService _clubPointIntegrationService;
        private readonly IPushNotificationService _pushNotificationService;
        private readonly IPetProfileClubGift _petProfileClubGift;

        public UserPetService(
            IDataBaseContext _context,
            IMapper mapper,
            IClubPetProfileCompletionService profileCompletionService,
            IClubPointIntegrationService clubPointIntegrationService,
            IPushNotificationService pushNotificationService,
            IPetProfileClubGift petProfileClubGift) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            _profileCompletionService = profileCompletionService;
            _clubPointIntegrationService = clubPointIntegrationService;
            _pushNotificationService = pushNotificationService;
            _petProfileClubGift = petProfileClubGift;
        }

        public override async Task<BaseResultDto<UserPetDto>> InsertAsyncDto(UserPetDto dto)
        {
            if (!NormalizeSize(dto))
                return new BaseResultDto<UserPetDto>(false, Resource.Notification.PansionPetSizeInvalid, dto);
            var result = await base.InsertAsyncDto(dto);
            if (!result.IsSuccess || result.Data == null)
                return result;

            var userPet = await _context.UserPets.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == result.Data.Id);
            if (_profileCompletionService.IsComplete(userPet))
            {
                await _clubPointIntegrationService.PetProfileCompletedAsync(userPet.UserId, userPet.Id);
                await _petProfileClubGift.GrantAsync(userPet.UserId, userPet.Id);
            }

            return result;
        }

        public async Task<BaseResultDto<UserPetDto>> UpdateAsyncDto(UserPetDto dto)
        {
            if (dto == null)
                return new BaseResultDto<UserPetDto>(false, Resource.Notification.InvalidData, dto);
            var userPet = await _context.UserPets.AsTracking()
                .FirstOrDefaultAsync(item =>
                    item.Id == dto.Id &&
                    item.UserId == dto.UserId &&
                    !item.Deleted);
            if (userPet == null)
                return new BaseResultDto<UserPetDto>(false, Resource.Notification.NothingFound, dto);

            if (!NormalizeSize(dto) && dto.Size != userPet.Size)
                return new BaseResultDto<UserPetDto>(false, Resource.Notification.PansionPetSizeInvalid, dto);
            mapper.Map(dto, userPet);
            await _context.SaveChangesAsync();

            if (_profileCompletionService.IsComplete(userPet))
            {
                await _clubPointIntegrationService.PetProfileCompletedAsync(userPet.UserId, userPet.Id);
                await _petProfileClubGift.GrantAsync(userPet.UserId, userPet.Id);
            }

            return new BaseResultDto<UserPetDto>(true, mapper.Map<UserPetDto>(userPet));
        }

        private static bool NormalizeSize(UserPetDto dto)
        {
            if (dto == null) return false;
            var size = VenuePetSizes.One(dto.Size);
            if (size == null && !string.IsNullOrWhiteSpace(dto.Size))
                return false;
            dto.Size = size;
            return true;
        }

        public async Task<BaseResultDto<UserPetVDto>> FindAsyncVDto(long id, bool includeInactive = false)
        {
            var item = await _context.UserPets.Include(s => s.User).Include(s => s.PetBreed).Include(s => s.PetBreed2).Include(s => s.Pet).Include(s => s.Picture).Include(s => s.UserPetPictures).ThenInclude(s => s.Picture)
                .FirstOrDefaultAsync(s => s.Id == id && !s.Deleted && (includeInactive || s.Active));
            if (item != null)
                return new BaseResultDto<UserPetVDto>(true, mapper.Map<UserPetVDto>(item));
            return new BaseResultDto<UserPetVDto>(false, mapper.Map<UserPetVDto>(item));
        }

        public UserPetSearchDto Search(UserPetInputDto dto) => SearchCore(dto, null, null);

        public UserPetSearchDto SearchForAdmin(UserPetInputDto dto, string ownerQuery) =>
            SearchCore(dto, ownerQuery, dto.Q);

        private UserPetSearchDto SearchCore(UserPetInputDto baseSearchDto, string ownerQuery, string petQuery)
        {
            var model = _context.UserPets.Include(s => s.User).Include(s => s.PetBreed).Include(s => s.PetBreed2).Include(s => s.Pet).Include(s => s.Picture).AsQueryable().Where(s => s.Deleted == false);
            if (baseSearchDto.UserId.HasValue)
            {
                model = model.Where(s => s.UserId == baseSearchDto.UserId.Value);
            }
            if (baseSearchDto.IsSterile.HasValue)
            {
                model = model.Where(s => s.IsSterile == baseSearchDto.IsSterile.Value);
            }
            if (baseSearchDto.PetBreedId.HasValue)
            {
                var petBreedId = baseSearchDto.PetBreedId.Value;

                model = model.Where(s => s.PetBreedId == petBreedId || s.PetBreed2Id == petBreedId);
            }
            if (baseSearchDto.Available.HasValue)
            {
                model = model.Where(s => s.Active == baseSearchDto.Available.Value);
            }
            if (!string.IsNullOrWhiteSpace(ownerQuery))
            {
                var ownerIds = UserNameOrMobileSearch.MatchingIds(_context.Users, ownerQuery);
                model = model.Where(s => ownerIds.Contains(s.UserId));
            }
            if (!string.IsNullOrWhiteSpace(petQuery))
            {
                var term = petQuery.Trim();
                var matchesMixedBreed = "میکس".Contains(term);
                model = model.Where(s => (s.Name ?? "").Contains(term)
                    || (s.Pet != null && s.Pet.Name.Contains(term))
                    || (s.PetBreed != null && s.PetBreed.Name.Contains(term))
                    || (s.IsMixBreed && (matchesMixedBreed || (s.PetBreed2 != null && s.PetBreed2.Name.Contains(term))))
                    || (s.MicroChipCode ?? "").Contains(term)
                    || (s.Size ?? "").Contains(term)
                    || (s.Weight ?? "").Contains(term));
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
                case Common.Enumerable.SortEnum.Name:
                    {
                        model = model.OrderByDescending(s => s.Name).ThenByDescending(s => s.Id);
                        break;
                    }
                default:
                    break;
            }
            return new UserPetSearchDto(baseSearchDto, model, mapper);
        }

        public async Task SendBirthdayPushesAsync(CancellationToken cancellationToken = default)
        {
            var tehranToday = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TehranTimeZone).Date;

            await SendBirthdayPushForDateAsync(PushTypeEnum.PushPetBirthday, tehranToday, cancellationToken);
            await SendBirthdayPushForDateAsync(PushTypeEnum.PushPetBirthdayUpcoming, tehranToday.AddDays(3), cancellationToken);
        }

        private async Task SendBirthdayPushForDateAsync(
            PushTypeEnum pushType,
            DateTime targetDate,
            CancellationToken cancellationToken)
        {
            var tehranToday = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TehranTimeZone).Date;
            var todayStart = TehranStartOfDay(tehranToday);
            var todayEnd = TehranStartOfDay(tehranToday.AddDays(1));
            var pushTypeId = (long)pushType;

            var alreadyNotifiedPetIds = await _context.PushNotifications
                .AsNoTracking()
                .Where(item =>
                    item.PushPattern.PushTypeId == pushTypeId &&
                    item.CreateDate >= todayStart &&
                    item.CreateDate < todayEnd)
                .Select(item => item.Token2)
                .ToListAsync(cancellationToken);

            var pets = await _context.UserPets
                .AsNoTracking()
                .Where(item =>
                    item.Active &&
                    !item.Deleted &&
                    !item.User.Deleted &&
                    !item.User.Locked &&
                    item.Birthday.Month == targetDate.Month &&
                    item.Birthday.Day == targetDate.Day)
                .Select(item => new { item.Id, item.UserId, item.Name })
                .ToListAsync(cancellationToken);

            foreach (var pet in pets)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var petKey = pet.Id.ToString();
                if (alreadyNotifiedPetIds.Contains(petKey))
                    continue;

                await _pushNotificationService.SendPushAsync(
                    pushType,
                    pet.UserId,
                    pet.Name,
                    petKey);
            }
        }

        private static DateTimeOffset TehranStartOfDay(DateTime value)
        {
            var date = DateTime.SpecifyKind(value.Date, DateTimeKind.Unspecified);
            return new DateTimeOffset(date, TehranTimeZone.GetUtcOffset(date));
        }
    }
}
