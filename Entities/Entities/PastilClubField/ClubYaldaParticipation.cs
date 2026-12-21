using System;

namespace Entities.Entities.PastilClubField;

public sealed class ClubYaldaParticipation
{
    public int Year { get; set; }
    public long UserId { get; set; }
    // صفر فقط یادآوری تکمیل پروفایل است و از تعداد هندوانه‌ها کم نمی‌کند.
    public int Chance { get; set; }
    public Guid SessionId { get; set; }
    public int? DrawTicket { get; set; }
    public DateTimeOffset OpenedAt { get; set; }
    public DateTimeOffset? DismissedAt { get; set; }
    public DateTimeOffset? DrawnAt { get; set; }
    public int? Slice { get; set; }
    public int? Prize { get; set; }
    public long? RewardRedemptionId { get; set; }
    public ClubRewardRedemption RewardRedemption { get; set; }
}
