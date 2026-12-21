using Application.Common.Interface;
using Entities.Entities.PastilAIField;
using Entities.Entities.PastilClubField;
using System;
using System.Linq;

namespace Application.Services.PastilAISrv
{
    public static class PastilAiQuotaPolicy
    {
        internal static IQueryable<ClubRewardRedemption> MessageCredits(IDataBaseContext context, long userId) =>
            context.ClubRewardRedemptions.Where(r => r.UserId == userId &&
                r.BenefitType == ClubRewardBenefitTypeEnum.PastilAIMessages &&
                r.Status == ClubRewardRedemptionStatusEnum.Completed &&
                r.RemainingAiMessages > 0 && r.ExpiresAt > DateTimeOffset.UtcNow);

        public static string Validate(PastilAiPlan plan, PastilAiDailyUsage usage, PastilAiInputType inputType, bool useGift = false)
        {
            if (!useGift && plan.DailyChatLimit.HasValue && usage.ChatCount >= plan.DailyChatLimit.Value)
                return Resource.Notification.PastilAiChatQuotaExceeded;
            if (inputType == PastilAiInputType.Image && plan.DailyImageLimit.HasValue && usage.ImageCount >= plan.DailyImageLimit.Value)
                return Resource.Notification.PastilAiImageQuotaExceeded;
            if (inputType == PastilAiInputType.Audio && plan.DailyAudioLimit.HasValue && usage.AudioCount >= plan.DailyAudioLimit.Value)
                return Resource.Notification.PastilAiAudioQuotaExceeded;
            if (inputType == PastilAiInputType.Video && plan.DailyVideoLimit.HasValue && usage.VideoCount >= plan.DailyVideoLimit.Value)
                return Resource.Notification.PastilAiVideoQuotaExceeded;
            return null;
        }
    }
}
