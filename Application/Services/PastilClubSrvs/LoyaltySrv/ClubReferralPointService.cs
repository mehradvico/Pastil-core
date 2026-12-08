using Application.Services.PastilClubSrvs.PointSrv.Dto;
using Application.Services.PastilClubSrvs.PointSrv.Iface;
using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.PastilClubSrvs.LoyaltySrv
{
    public class ClubReferralPointService
    {
        private readonly IDataBaseContext _context;
        private readonly IClubPointService _points;
        public ClubReferralPointService(IDataBaseContext context, IClubPointService points) { _context = context; _points = points; }

        public async Task AwardAsync(string snapshotId, CancellationToken cancellationToken)
        {
            var snapshot = await _context.ClubOrderPointSnapshots.AsTracking().SingleOrDefaultAsync(s => s.Id == snapshotId, cancellationToken);
            if (snapshot == null || snapshot.ReferralProcessed || snapshot.Reversed || snapshot.CompletedAtUtc == null) return;
            var first = await _context.ClubOrderPointSnapshots.AsNoTracking()
                .Where(s => s.UserId == snapshot.UserId && s.CompletedAtUtc != null)
                .OrderBy(s => s.CompletedAtUtc).ThenBy(s => s.Id).Select(s => s.Id).FirstAsync(cancellationToken);
            snapshot.ReferralProcessed = true;
            if (first == snapshotId && snapshot.ReferrerUserId.HasValue && snapshot.PaidItems >= snapshot.ReferralMinimumPaid)
            {
                var now = DateTimeOffset.UtcNow;
                var rule = await _context.ClubPointRules.AsNoTracking().SingleOrDefaultAsync(r =>
                    r.EventType == ClubPointEventTypeEnum.UserReferralReferrer && r.Active &&
                    (!r.StartDate.HasValue || r.StartDate <= now) && (!r.EndDate.HasValue || r.EndDate >= now), cancellationToken);
                var amount = Math.Min(ClubLoyaltyPolicy.Portion(snapshot.PaidItems, snapshot.ReferralRateBps) / snapshot.PointValue,
                    snapshot.ReferralMaximumPoints);
                if (rule != null && amount > 0)
                {
                    var result = await _points.EarnAsync(new ClubPointChangeDto
                    {
                        UserId = snapshot.ReferrerUserId.Value, Amount = amount, TransactionType = ClubPointTransactionTypeEnum.ReferralEarn,
                        SourceType = ClubPointSourceTypeEnum.UserReferral, SourceId = snapshot.UserId,
                        IdempotencyKey = $"club-point:referrer-reward:{snapshot.UserId}", Description = "پاداش اولین سفارش تکمیل‌شده دوست",
                        PointRuleId = rule.Id, DailyLimit = rule.DailyLimit, MonthlyLimit = rule.MonthlyLimit, LifetimeLimit = rule.LifetimeLimit
                    }, cancellationToken);
                    if (!result.IsSuccess) throw new InvalidOperationException("CLUB_REFERRAL_AWARD_FAILED");
                    if (result.Data != null) snapshot.ReferrerPointsGranted = amount;
                }
            }
            await _context.SaveChangesAsync(cancellationToken);
        }

        public async Task ReverseAsync(string snapshotId, CancellationToken cancellationToken)
        {
            var snapshot = await _context.ClubOrderPointSnapshots.AsNoTracking().SingleOrDefaultAsync(s => s.Id == snapshotId, cancellationToken);
            if (snapshot?.ReferrerUserId == null || snapshot.ReferrerPointsGranted <= 0) return;
            var key = $"club-point:referrer-reward:{snapshot.UserId}";
            var original = await _context.ClubPointTransactions.AsNoTracking().SingleOrDefaultAsync(t => t.IdempotencyKey == key, cancellationToken);
            if (original == null) return;
            var result = await _points.ReverseEarnAsync(new ClubPointChangeDto
            {
                UserId = snapshot.ReferrerUserId.Value, Amount = snapshot.ReferrerPointsGranted,
                SourceType = ClubPointSourceTypeEnum.UserReferral, SourceId = snapshot.UserId, ParentTransactionId = original.Id,
                IdempotencyKey = $"{key}:reverse", Description = "برگشت پاداش سفارش دوست پس از لغو یا مرجوعی کامل"
            }, cancellationToken);
            if (!result.IsSuccess) throw new InvalidOperationException("CLUB_REFERRAL_REVERSE_FAILED");
        }
    }
}
