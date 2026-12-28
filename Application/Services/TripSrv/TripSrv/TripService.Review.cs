using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Services.TripSrv.TripSrv.Dto;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Application.Services.TripSrv.TripSrv
{
    public partial class TripService
    {
        private static readonly HashSet<string> FeedbackTags = new(StringComparer.Ordinal)
        {
            "pet_happy", "pet_calm", "kind_driver", "safe_transport", "on_time", "good_updates", "clean_vehicle",
            "pet_distressed", "poor_handling", "unsafe_transport", "late_handoff", "no_updates", "unclean_vehicle", "poor_coordination"
        };

        internal static string[] ReadFeedbackTags(string json) =>
            string.IsNullOrEmpty(json) ? Array.Empty<string>() : JsonSerializer.Deserialize<string[]>(json) ?? Array.Empty<string>();

        public async Task<BaseResultDto<long?>> GetPendingReviewTripIdAsync(long userId)
        {
            var cutoff = DateTime.Now.AddDays(-Application.Services.ReservationReviewSrv.CustomerBookingReviews.ReviewDays);
            var tripId = await _context.Trips.AsNoTracking()
                .Where(t => t.UserId == userId && userId > 0 && t.DriverId.HasValue && t.ProgressUpdateDate > cutoff &&
                    t.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted && t.UserRate == 0)
                .OrderByDescending(t => t.ProgressUpdateDate)
                .ThenByDescending(t => t.Id)
                .Select(t => (long?)t.Id).FirstOrDefaultAsync();
            return new BaseResultDto<long?>(true, tripId);
        }

        public async Task<BaseResultDto<long?>> ClaimReviewPromptAsync(long userId, long? tripId)
        {
            var cutoff = DateTime.Now.AddDays(-Application.Services.ReservationReviewSrv.CustomerBookingReviews.ReviewDays);
            var pending = _context.Trips.Where(t => t.UserId == userId && t.DriverId != null && t.UserRate == 0 &&
                t.ReviewPromptShownAtUtc == null && t.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted &&
                t.ProgressUpdateDate > cutoff && (!tripId.HasValue || t.Id == tripId));
            var id = await pending.OrderByDescending(t => t.ProgressUpdateDate).ThenByDescending(t => t.Id)
                .Select(t => (long?)t.Id).FirstOrDefaultAsync();
            if (!id.HasValue) return new BaseResultDto<long?>(true, (long?)null);
            var now = DateTime.UtcNow;
            var claimed = await pending.Where(t => t.Id == id).ExecuteUpdateAsync(set =>
                set.SetProperty(t => t.ReviewPromptShownAtUtc, (DateTime?)now));
            return new BaseResultDto<long?>(true, claimed == 1 ? id : null);
        }

        public async Task<BaseResultDto<TripReviewDto>> ReviewAsync(long tripId, long userId, TripReviewDto dto)
        {
            if (dto == null || dto.UserRate < 1 || dto.UserRate > 5)
                return new BaseResultDto<TripReviewDto>(false, "برای سفر از ۱ تا ۵ ستاره انتخاب کنید.", null, 400);

            var comment = dto.UserComment?.Trim();
            if (comment?.Length > 500)
                return new BaseResultDto<TripReviewDto>(false, "نظر دربارهٔ سفر باید حداکثر ۵۰۰ نویسه باشد.", null, 400);

            var tags = dto.UserFeedbackTags ?? Array.Empty<string>();
            if (tags.Length > FeedbackTags.Count || tags.Any(tag => !FeedbackTags.Contains(tag)))
                return new BaseResultDto<TripReviewDto>(false, "یک یا چند گزینهٔ بازخورد سفر معتبر نیست.", null, 400);

            tags = tags.Distinct(StringComparer.Ordinal).OrderBy(tag => tag, StringComparer.Ordinal).ToArray();
            comment = string.IsNullOrEmpty(comment) ? null : comment;
            var tagsJson = tags.Length == 0 ? null : JsonSerializer.Serialize(tags);
            var eligibleTrip = _context.Trips.Where(t => t.Id == tripId && t.UserId == userId && userId > 0 &&
                t.DriverId.HasValue && t.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted);

            var cutoff = DateTime.Now.AddDays(-Application.Services.ReservationReviewSrv.CustomerBookingReviews.ReviewDays);
            var updated = await eligibleTrip.Where(t => t.UserRate == 0 && t.ProgressUpdateDate > cutoff).ExecuteUpdateAsync(set => set
                .SetProperty(t => t.UserRate, dto.UserRate)
                .SetProperty(t => t.UserComment, comment)
                .SetProperty(t => t.UserFeedbackTagsJson, tagsJson));

            if (updated > 0)
                return new BaseResultDto<TripReviewDto>(true, new TripReviewDto
                {
                    UserRate = dto.UserRate,
                    UserComment = comment,
                    UserFeedbackTags = tags
                });

            var existing = await eligibleTrip.AsNoTracking()
                .Select(t => new { t.UserRate, t.UserComment, t.UserFeedbackTagsJson })
                .FirstOrDefaultAsync();

            if (existing == null)
                return new BaseResultDto<TripReviewDto>(false, "ثبت نظر فقط برای سفر تکمیل‌شدهٔ خودتان امکان‌پذیر است.", null, 409);

            if (existing.UserRate == 0)
                return new BaseResultDto<TripReviewDto>(false, "مهلت هفت‌روزهٔ ثبت نظر این سفر به پایان رسیده است.", null, 410);

            var saved = new TripReviewDto
            {
                UserRate = existing.UserRate,
                UserComment = existing.UserComment,
                UserFeedbackTags = ReadFeedbackTags(existing.UserFeedbackTagsJson)
            };
            return saved.UserRate == dto.UserRate && saved.UserComment == comment && saved.UserFeedbackTags.SequenceEqual(tags)
                ? new BaseResultDto<TripReviewDto>(true, saved)
                : new BaseResultDto<TripReviewDto>(false, "نظر این سفر قبلاً ثبت شده است.", saved, 409);
        }
    }
}
