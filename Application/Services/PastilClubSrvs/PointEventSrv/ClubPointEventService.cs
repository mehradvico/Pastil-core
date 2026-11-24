using Application.Common.Dto.Result;
using Application.Services.PastilClubSrvs.PointEventSrv.Dto;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Application.Services.PastilClubSrvs.PointSrv.Dto;
using Application.Services.PastilClubSrvs.PointSrv.Iface;
using Application.Services.PastilClubSrvs.LoyaltySrv;
using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.PastilClubSrvs.PointEventSrv
{
    public class ClubPointEventService : IClubPointEventService
    {
        private readonly IDataBaseContext _context;
        private readonly IClubPointService _clubPointService;
        private readonly IClubLoyaltyService _loyalty;
        private readonly ClubReferralPointService _referrals;

        public ClubPointEventService(IDataBaseContext context, IClubPointService clubPointService, IClubLoyaltyService loyalty, ClubReferralPointService referrals)
        {
            _context = context;
            _clubPointService = clubPointService;
            _loyalty = loyalty;
            _referrals = referrals;
        }

        public Task<BaseResultDto<ClubPointTransactionVDto>> AwardAsync(
            ClubPointEventDto dto, CancellationToken cancellationToken = default) =>
            WithUserLockAsync(dto, () => AwardCoreAsync(dto, cancellationToken), cancellationToken);

        private async Task<BaseResultDto<ClubPointTransactionVDto>> AwardCoreAsync(
            ClubPointEventDto dto,
            CancellationToken cancellationToken = default)
        {
            if (!IsValid(dto))
                return new BaseResultDto<ClubPointTransactionVDto>(false, "CLUB_POINT_EVENT_INVALID", null);

            var idempotencyKey = ClubPointEventKeyFactory.BuildAwardKey(dto);
            var existing = await _context.ClubPointTransactions.AsNoTracking()
                .AnyAsync(item => item.IdempotencyKey == idempotencyKey, cancellationToken);
            if (existing)
                return new BaseResultDto<ClubPointTransactionVDto>(true, null);

            if (ClubLoyaltyPolicy.IsOrder(dto.SourceType))
            {
                var amount = await _loyalty.CompleteAsync(dto.UserId, dto.SourceType, dto.SourceKey, cancellationToken);
                await _referrals.AwardAsync(ClubLoyaltyService.Key(dto.SourceType, dto.SourceKey), cancellationToken);
                if (amount <= 0) return new BaseResultDto<ClubPointTransactionVDto>(true, null);
                var result = await _clubPointService.EarnAsync(new ClubPointChangeDto
                {
                    UserId = dto.UserId, Amount = amount, SourceType = dto.SourceType, SourceId = dto.SourceId,
                    IdempotencyKey = idempotencyKey, Description = dto.Description, CreatedByUserId = dto.UserId
                }, cancellationToken);
                if (result.IsSuccess)
                {
                    var key = ClubLoyaltyService.Key(dto.SourceType, dto.SourceKey);
                    var snapshot = await _context.ClubOrderPointSnapshots.AsTracking().SingleAsync(s => s.Id == key, cancellationToken);
                    snapshot.Awarded = true;
                    await _context.SaveChangesAsync(cancellationToken);
                }
                return result;
            }

            // Referral awards are tied to a paid completed order, never to signup.
            if (dto.EventType is ClubPointEventTypeEnum.UserReferralReferrer or ClubPointEventTypeEnum.UserReferralReferee or ClubPointEventTypeEnum.BusinessReferralUser)
                return new BaseResultDto<ClubPointTransactionVDto>(true, null);

            if (dto.EventType == ClubPointEventTypeEnum.PetProfileCompleted)
            {
                var firstPetId = await _context.UserPets.AsNoTracking().Where(p => p.UserId == dto.UserId)
                    .OrderBy(p => p.Id).Select(p => (long?)p.Id).FirstOrDefaultAsync(cancellationToken);
                if (firstPetId == dto.SourceId) return new BaseResultDto<ClubPointTransactionVDto>(true, null);
            }
            if (dto.EventType == ClubPointEventTypeEnum.MemoryCreated &&
                !await _context.Memories.AsNoTracking().AnyAsync(m => m.Id == dto.SourceId && !m.Deleted && m.Text.Trim().Length >= 20, cancellationToken))
                return new BaseResultDto<ClubPointTransactionVDto>(true, null);

            var now = DateTimeOffset.UtcNow;
            var rule = await _context.ClubPointRules.AsNoTracking()
                .FirstOrDefaultAsync(item =>
                    item.EventType == dto.EventType &&
                    item.Active &&
                    (!item.StartDate.HasValue || item.StartDate <= now) &&
                    (!item.EndDate.HasValue || item.EndDate >= now),
                    cancellationToken);
            if (rule == null)
                return new BaseResultDto<ClubPointTransactionVDto>(true, null);

            return await _clubPointService.EarnAsync(new ClubPointChangeDto
            {
                UserId = dto.UserId,
                Amount = rule.PointAmount,
                TransactionType = dto.EventType is
                    ClubPointEventTypeEnum.UserReferralReferrer or
                    ClubPointEventTypeEnum.UserReferralReferee or
                    ClubPointEventTypeEnum.BusinessReferralUser
                        ? ClubPointTransactionTypeEnum.ReferralEarn
                        : ClubPointTransactionTypeEnum.Earn,
                SourceType = dto.SourceType,
                SourceId = dto.SourceId,
                PointRuleId = rule.Id,
                DailyLimit = rule.DailyLimit,
                MonthlyLimit = rule.MonthlyLimit,
                LifetimeLimit = rule.LifetimeLimit,
                Description = dto.Description,
                IdempotencyKey = idempotencyKey,
                CreatedByUserId = dto.UserId
            }, cancellationToken);
        }

        public Task<BaseResultDto<ClubPointTransactionVDto>> ReverseAsync(
            ClubPointEventDto dto, CancellationToken cancellationToken = default) =>
            WithUserLockAsync(dto, () => ReverseCoreAsync(dto, cancellationToken), cancellationToken);

        private async Task<BaseResultDto<ClubPointTransactionVDto>> ReverseCoreAsync(
            ClubPointEventDto dto,
            CancellationToken cancellationToken = default)
        {
            if (!IsValid(dto))
                return new BaseResultDto<ClubPointTransactionVDto>(false, "CLUB_POINT_EVENT_INVALID", null);

            if (ClubLoyaltyPolicy.IsOrder(dto.SourceType))
            {
                await _loyalty.ReverseAsync(dto.UserId, dto.SourceType, dto.SourceKey, cancellationToken);
                await _referrals.ReverseAsync(ClubLoyaltyService.Key(dto.SourceType, dto.SourceKey), cancellationToken);
            }

            var originalKey = ClubPointEventKeyFactory.BuildAwardKey(dto);
            var original = await _context.ClubPointTransactions.AsNoTracking()
                .FirstOrDefaultAsync(item => item.IdempotencyKey == originalKey, cancellationToken);
            if (original == null)
                return new BaseResultDto<ClubPointTransactionVDto>(true, null);

            return await _clubPointService.ReverseEarnAsync(new ClubPointChangeDto
            {
                UserId = dto.UserId,
                Amount = Math.Abs(original.Amount),
                SourceType = dto.SourceType,
                SourceId = dto.SourceId,
                PointRuleId = original.PointRuleId,
                ParentTransactionId = original.Id,
                Description = dto.Description,
                IdempotencyKey = ClubPointEventKeyFactory.BuildReverseKey(dto),
                CreatedByUserId = dto.UserId
            }, cancellationToken);
        }

        private async Task<BaseResultDto<ClubPointTransactionVDto>> WithUserLockAsync(ClubPointEventDto dto,
            Func<Task<BaseResultDto<ClubPointTransactionVDto>>> action, CancellationToken cancellationToken)
        {
            if (!IsValid(dto)) return new BaseResultDto<ClubPointTransactionVDto>(false, "CLUB_POINT_EVENT_INVALID", null);
            await using var transaction = _context.CurrentTransaction == null
                ? await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken) : null;
            await _context.AcquireTransactionLockAsync($"club-point-user:{dto.UserId}", cancellationToken: cancellationToken);
            var result = await action();
            if (result.IsSuccess && transaction != null) await transaction.CommitAsync(cancellationToken);
            return result;
        }

        private static bool IsValid(ClubPointEventDto dto)
        {
            return dto != null &&
                   dto.UserId > 0 &&
                   Enum.IsDefined(dto.EventType) &&
                   Enum.IsDefined(dto.SourceType) &&
                   !string.IsNullOrWhiteSpace(dto.SourceKey);
        }

    }
}
