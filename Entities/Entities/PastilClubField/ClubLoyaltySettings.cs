using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Entities.Entities.PastilClubField
{
    public class ClubLoyaltySettings
    {
        public int Id { get; set; } = 1;
        public int Version { get; set; } = 1;
        public int CapBps { get; set; } = 400;
        public long CapAmount { get; set; } = 2000000;
        public int CommissionShareBps { get; set; } = 5000;
        public long PointValue { get; set; } = 150;
        public long MinimumPaidForPoints { get; set; } = 200000;
        public int BronzeRateBps { get; set; } = 150;
        public int SilverRateBps { get; set; } = 200;
        public int GoldRateBps { get; set; } = 300;
        public int TierWindowDays { get; set; } = 90;
        public int SilverMinimumOrders { get; set; } = 3;
        public int GoldMinimumOrders { get; set; } = 6;
        public long GoldMinimumGross { get; set; } = 15000000;
        [JsonIgnore]
        public string AdditionalTiersJson { get; set; }
        [NotMapped]
        public ClubAdditionalTier[] AdditionalTiers { get; set; }
        public int ProductReturnWindowDays { get; set; } = 3;
        public int ReferralRateBps { get; set; } = 200;
        public long ReferralMaximumPoints { get; set; } = 1000;
        public long ReferralMinimumPaid { get; set; } = 500000;
        public System.DateTime UpdatedAtUtc { get; set; }
        public long? UpdatedByAdminId { get; set; }
    }

    public record ClubAdditionalTier(string Name, int RateBps, int? MinimumOrders, long? MinimumGross);
}
