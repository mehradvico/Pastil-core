namespace Entities.Entities.PastilClubField
{
    public class ClubOrderPointSnapshot
    {
        // Namespaced source key: product order IDs are strings, reserve IDs are numeric.
        public string Id { get; set; }
        public long UserId { get; set; }
        public ClubPointSourceTypeEnum SourceType { get; set; }
        public string SourceKey { get; set; }
        public long Gross { get; set; }
        public long Commission { get; set; }
        public long Cap { get; set; }
        public int CapBps { get; set; }
        public long CapAmount { get; set; }
        public int CommissionShareBps { get; set; }
        public int ProductReturnWindowDays { get; set; }
        public string CommissionSnapshotJson { get; set; }
        public long DiscountTotal { get; set; }
        public long PaidItems { get; set; }
        public string Tier { get; set; }
        public int TierRateBps { get; set; }
        public long PointValue { get; set; }
        public long MinimumPaidForPoints { get; set; }
        public long PointsToEarn { get; set; }
        public int SettingsVersion { get; set; }
        public System.DateTime PaidAtUtc { get; set; }
        public System.DateTime? CompletedAtUtc { get; set; }
        public System.DateTime? AvailableAtUtc { get; set; }
        public bool Reversed { get; set; }
        public bool Awarded { get; set; }
        public long? ReferrerUserId { get; set; }
        public int ReferralRateBps { get; set; }
        public long ReferralMaximumPoints { get; set; }
        public long ReferralMinimumPaid { get; set; }
        public long ReferrerPointsGranted { get; set; }
        public bool ReferralProcessed { get; set; }
    }
}
