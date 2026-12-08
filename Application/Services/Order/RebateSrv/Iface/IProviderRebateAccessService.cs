using Entities.Entities.PastilClubField;
using System.Threading.Tasks;

namespace Application.Services.Order.RebateSrv.Iface;

public interface IProviderRebateAccessService
{
    Task<bool> OwnsAsync(ClubRewardTargetTypeEnum type, long targetId, long userId, bool approvedOnly = false);
    Task<bool> CouponBelongsAsync(long id, ClubRewardTargetTypeEnum type, long targetId);
}
