using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Services.Accounting.UserSrv;
using Application.Services.Filing.PictureSrv.Dto;
using Application.Services.MemorySrvs.MemorySrv.Dto;
using Application.Services.MemorySrvs.MemorySrv.Iface;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.MemorySrvs.MemorySrv
{
    public class MemoryService : IMemoryService
    {
        private static readonly TimeZoneInfo TehranTimeZone = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

        private readonly IDataBaseContext _context;
        private readonly IClubPointIntegrationService _clubPointIntegrationService;

        public MemoryService(
            IDataBaseContext context,
            IClubPointIntegrationService clubPointIntegrationService)
        {
            _context = context;
            _clubPointIntegrationService = clubPointIntegrationService;
        }

        public async Task<BaseResultDto<MemoryVDto>> FindAsync(
            long id,
            long? userId,
            CancellationToken cancellationToken = default)
        {
            var query = BaseQuery().Where(item => item.MemoryId == id);
            if (userId.HasValue)
                query = query.Where(item => item.UserId == userId.Value);

            var item = await Project(query, userId.HasValue).FirstOrDefaultAsync(cancellationToken);
            return item == null
                ? new BaseResultDto<MemoryVDto>(false, Resource.Notification.MemoryNotFound, null)
                : new BaseResultDto<MemoryVDto>(true, item);
        }

        public async Task<MemorySearchDto> SearchAsync(
            MemoryInputDto dto,
            long? userId,
            CancellationToken cancellationToken = default,
            string ownerQuery = null)
        {
            dto.PageIndex = Math.Max(1, dto.PageIndex);
            dto.PageSize = Math.Clamp(dto.PageSize, 1, 100);

            var query = BaseQuery();
            if (userId.HasValue)
                query = query.Where(item => item.UserId == userId.Value);
            else if (dto.UserId.HasValue)
                query = query.Where(item => item.UserId == dto.UserId.Value);

            if (!userId.HasValue && !string.IsNullOrWhiteSpace(ownerQuery))
            {
                var ownerIds = UserNameOrMobileSearch.MatchingIds(_context.Users, ownerQuery);
                query = query.Where(item => ownerIds.Contains(item.UserId));
            }

            if (dto.UserPetId.HasValue)
                query = query.Where(item => item.UserPetId == dto.UserPetId.Value);

            if (userId.HasValue && dto.HasLocation)
                query = query.Where(item => item.Memory.Latitude.HasValue && item.Memory.Longitude.HasValue);

            if (!string.IsNullOrWhiteSpace(dto.Q))
            {
                var text = dto.Q.Trim();
                query = query.Where(item => item.Memory.Text.Contains(text) || item.UserPet.Name.Contains(text));
            }

            if (dto.Date.HasValue)
            {
                var from = TehranStartOfDay(dto.Date.Value);
                var to = TehranStartOfDay(dto.Date.Value.AddDays(1));
                query = query.Where(item => item.Memory.MemoryDate >= from && item.Memory.MemoryDate < to);
            }
            else
            {
                if (dto.FromDate.HasValue)
                {
                    var from = TehranStartOfDay(dto.FromDate.Value);
                    query = query.Where(item => item.Memory.MemoryDate >= from);
                }

                if (dto.ToDate.HasValue)
                {
                    var to = TehranStartOfDay(dto.ToDate.Value.AddDays(1));
                    query = query.Where(item => item.Memory.MemoryDate < to);
                }
            }

            query = dto.SortBy == SortEnum.Old
                ? query.OrderBy(item => item.Memory.MemoryDate).ThenBy(item => item.MemoryId)
                : query.OrderByDescending(item => item.Memory.MemoryDate).ThenByDescending(item => item.MemoryId);

            var totalCount = await query.CountAsync(cancellationToken);
            var list = await Project(query, userId.HasValue)
                .Skip((dto.PageIndex - 1) * dto.PageSize)
                .Take(dto.PageSize)
                .ToListAsync(cancellationToken);

            return new MemorySearchDto
            {
                PageIndex = dto.PageIndex,
                PageSize = dto.PageSize,
                Q = dto.Q,
                SortBy = dto.SortBy,
                TotalCount = totalCount,
                List = list,
                UserId = userId ?? dto.UserId,
                UserPetId = dto.UserPetId,
                Date = dto.Date,
                FromDate = dto.FromDate,
                ToDate = dto.ToDate
            };
        }

        public async Task<BaseResultDto<MemoryVDto>> InsertAsync(
            long userId,
            MemoryDto dto,
            CancellationToken cancellationToken = default)
        {
            var validation = await ValidateAsync(userId, dto, cancellationToken);
            if (validation != null)
                return validation;

            var now = DateTime.Now;
            var hasLocation = dto.Latitude is >= -90 and <= 90 && dto.Longitude is >= -180 and <= 180
                && (dto.Latitude != 0 || dto.Longitude != 0);
            var memory = new Memory
            {
                Text = dto.Text.Trim(),
                MemoryDate = dto.MemoryDate,
                PictureId = dto.PictureId,
                Latitude = hasLocation ? dto.Latitude : null,
                Longitude = hasLocation ? dto.Longitude : null,
                CreateDate = now,
                Deleted = false
            };

            var userMemory = new UserMemory
            {
                UserId = userId,
                UserPetId = dto.UserPetId,
                Memory = memory,
                CreateDate = now,
                Deleted = false
            };

            await _context.UserMemories.AddAsync(userMemory, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);

            await _clubPointIntegrationService.MemoryCreatedAsync(
                userId,
                memory.Id,
                memory.MemoryDate,
                cancellationToken);

            return await FindAsync(memory.Id, userId, cancellationToken);
        }

        public async Task<BaseResultDto<MemoryVDto>> UpdateAsync(
            long userId,
            MemoryDto dto,
            CancellationToken cancellationToken = default)
        {
            if (dto.Id <= 0)
                return new BaseResultDto<MemoryVDto>(false, Resource.Notification.MemoryIdIsInvalid, null);

            var validation = await ValidateAsync(userId, dto, cancellationToken);
            if (validation != null)
                return validation;

            var userMemory = await _context.UserMemories
                .Include(item => item.Memory)
                .FirstOrDefaultAsync(item =>
                    item.MemoryId == dto.Id &&
                    item.UserId == userId &&
                    !item.Deleted &&
                    !item.Memory.Deleted,
                    cancellationToken);

            if (userMemory == null)
                return new BaseResultDto<MemoryVDto>(false, Resource.Notification.MemoryNotFound, null);

            var previousMemoryDate = userMemory.Memory.MemoryDate;
            userMemory.UserPetId = dto.UserPetId;
            userMemory.Memory.Text = dto.Text.Trim();
            userMemory.Memory.MemoryDate = dto.MemoryDate;
            userMemory.Memory.PictureId = dto.PictureId;
            userMemory.Memory.UpdateDate = DateTime.Now;

            await _context.SaveChangesAsync(cancellationToken);

            if (!IsSameTehranDay(previousMemoryDate, dto.MemoryDate))
            {
                await _clubPointIntegrationService.MemoryReversedAsync(
                    userId,
                    userMemory.MemoryId,
                    previousMemoryDate,
                    cancellationToken);
            }

            await _clubPointIntegrationService.MemoryCreatedAsync(
                userId,
                userMemory.MemoryId,
                dto.MemoryDate,
                cancellationToken);

            return await FindAsync(dto.Id, userId, cancellationToken);
        }

        public async Task<BaseResultDto> DeleteAsync(
            long userId,
            long id,
            CancellationToken cancellationToken = default)
        {
            var userMemory = await _context.UserMemories
                .Include(item => item.Memory)
                .FirstOrDefaultAsync(item =>
                    item.MemoryId == id &&
                    item.UserId == userId &&
                    !item.Deleted &&
                    !item.Memory.Deleted,
                    cancellationToken);

            if (userMemory == null)
                return new BaseResultDto(false, Resource.Notification.MemoryNotFound);

            userMemory.Deleted = true;
            userMemory.Memory.Deleted = true;
            userMemory.Memory.UpdateDate = DateTime.Now;
            await _context.SaveChangesAsync(cancellationToken);

            await _clubPointIntegrationService.MemoryReversedAsync(
                userId,
                userMemory.MemoryId,
                userMemory.Memory.MemoryDate,
                cancellationToken);

            return new BaseResultDto(true);
        }

        private async Task<BaseResultDto<MemoryVDto>> ValidateAsync(
            long userId,
            MemoryDto dto,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(dto.Text))
                return new BaseResultDto<MemoryVDto>(false, Resource.Notification.MemoryTextRequired, null);

            if (dto.Text.Trim().Length > 4000)
                return new BaseResultDto<MemoryVDto>(false, Resource.Notification.MemoryTextMaxLength4000, null);

            if (dto.MemoryDate == default)
                return new BaseResultDto<MemoryVDto>(false, Resource.Notification.MemoryDateTimeRequired, null);

            if (dto.MemoryDate > DateTimeOffset.UtcNow.AddMinutes(5))
                return new BaseResultDto<MemoryVDto>(false, Resource.Notification.MemoryDateCannotBeInFuture, null);

            var ownsPet = await _context.UserPets.AnyAsync(item =>
                item.Id == dto.UserPetId &&
                item.UserId == userId &&
                item.Active &&
                !item.Deleted,
                cancellationToken);

            if (!ownsPet)
                return new BaseResultDto<MemoryVDto>(false, Resource.Notification.MemorySelectedPetDoesNotBelongToUser, null);

            if (dto.PictureId.HasValue &&
                !await _context.Pictures.AnyAsync(item => item.Id == dto.PictureId.Value, cancellationToken))
            {
                return new BaseResultDto<MemoryVDto>(false, Resource.Notification.MemorySelectedPictureNotFound, null);
            }

            var memoryDate = TimeZoneInfo.ConvertTime(dto.MemoryDate, TehranTimeZone).Date;
            var from = TehranStartOfDay(memoryDate);
            var to = TehranStartOfDay(memoryDate.AddDays(1));
            var duplicateDay = await _context.UserMemories.AnyAsync(item =>
                item.UserId == userId &&
                item.MemoryId != dto.Id &&
                !item.Deleted &&
                !item.Memory.Deleted &&
                item.Memory.MemoryDate >= from &&
                item.Memory.MemoryDate < to,
                cancellationToken);
            if (duplicateDay)
                return new BaseResultDto<MemoryVDto>(false, Resource.Notification.MemoryAlreadyExistsForDay, null);

            return null;
        }

        private IQueryable<UserMemory> BaseQuery() =>
            _context.UserMemories
                .AsNoTracking()
                .Where(item => !item.Deleted && !item.Memory.Deleted);

        private static DateTimeOffset TehranStartOfDay(DateTime value)
        {
            var date = DateTime.SpecifyKind(value.Date, DateTimeKind.Unspecified);
            return new DateTimeOffset(date, TehranTimeZone.GetUtcOffset(date));
        }

        private static bool IsSameTehranDay(DateTimeOffset first, DateTimeOffset second)
        {
            return TimeZoneInfo.ConvertTime(first, TehranTimeZone).Date ==
                   TimeZoneInfo.ConvertTime(second, TehranTimeZone).Date;
        }

        private static IQueryable<MemoryVDto> Project(IQueryable<UserMemory> query, bool includeLocation) =>
            query.Select(item => new MemoryVDto
            {
                Id = item.MemoryId,
                Text = item.Memory.Text,
                MemoryDate = item.Memory.MemoryDate,
                CreateDate = item.Memory.CreateDate,
                UpdateDate = item.Memory.UpdateDate,
                PictureId = item.Memory.PictureId,
                Latitude = includeLocation ? item.Memory.Latitude : null,
                Longitude = includeLocation ? item.Memory.Longitude : null,
                Picture = item.Memory.Picture == null
                    ? null
                    : new PictureVDto
                    {
                        UpdateDate = item.Memory.Picture.UpdateDate, Id = item.Memory.Picture.Id,
                        Url = item.Memory.Picture.Url + "/" + item.Memory.Picture.Name,
                        BaseUrl = item.Memory.Picture.Url,
                        GuidName = item.Memory.Picture.GuidName,
                        Extension = item.Memory.Picture.Extension,
                        OrginalName = item.Memory.Picture.OrginalName
                    },
                UserPetId = item.UserPetId,
                UserPetName = item.UserPet.Name,
                UserPetPicture = item.UserPet.Picture == null
                    ? null
                    : new PictureVDto
                    {
                        UpdateDate = item.UserPet.Picture.UpdateDate, Id = item.UserPet.Picture.Id,
                        Url = item.UserPet.Picture.Url + "/" + item.UserPet.Picture.Name,
                        BaseUrl = item.UserPet.Picture.Url,
                        GuidName = item.UserPet.Picture.GuidName,
                        Extension = item.UserPet.Picture.Extension,
                        OrginalName = item.UserPet.Picture.OrginalName
                    },
                UserId = item.UserId,
                UserFullName = (item.User.FirstName + " " + item.User.LastName).Trim(),
                UserMobile = item.User.Mobile
            });
    }
}
