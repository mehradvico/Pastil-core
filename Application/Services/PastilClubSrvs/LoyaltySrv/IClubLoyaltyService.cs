using Entities.Entities.PastilClubField;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.PastilClubSrvs.LoyaltySrv
{
    public interface IClubLoyaltyService
    {
        Task<ClubLoyaltySettings> SettingsAsync(CancellationToken cancellationToken = default);
        Task<Application.Common.Dto.Result.BaseResultDto<ClubLoyaltySettings>> UpdateSettingsAsync(ClubLoyaltySettings input,
            long adminId, CancellationToken cancellationToken = default);
        Task<ClubTierSummary> TierAsync(long userId, CancellationToken cancellationToken = default);
        Task CapturePaymentAsync(long userId, ClubPointSourceTypeEnum source, string sourceKey,
            double gross, double commission, double pastilDiscount, double paidItems,
            CancellationToken cancellationToken = default, string commissionSnapshotJson = null);
        Task ReduceProductOrderAsync(Entities.Entities.ProductOrder order, CancellationToken cancellationToken = default);
        Task<long> CompleteAsync(long userId, ClubPointSourceTypeEnum source, string sourceKey,
            CancellationToken cancellationToken = default);
        Task ReverseAsync(long userId, ClubPointSourceTypeEnum source, string sourceKey,
            CancellationToken cancellationToken = default);
    }

    public class ClubTierSummary
    {
        public string Tier { get; set; }
        public int TierRateBps { get; set; }
        public string AdditionalTierName { get; set; }
        public int? AdditionalTierLevel { get; set; }
        public int CompletedOrders { get; set; }
        public long CompletedGross { get; set; }
        public int WindowDays { get; set; }
        public int SilverMinimumOrders { get; set; }
        public int GoldMinimumOrders { get; set; }
        public long GoldMinimumGross { get; set; }
        public int BronzeRateBps { get; set; }
        public int SilverRateBps { get; set; }
        public int GoldRateBps { get; set; }
        public long PointValue { get; set; }
    }
}
