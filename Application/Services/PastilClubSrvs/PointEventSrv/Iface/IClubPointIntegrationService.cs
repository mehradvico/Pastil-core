using System;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.PastilClubSrvs.PointEventSrv.Iface
{
    public interface IClubPointIntegrationService
    {
        Task CapturePaymentAsync(long userId, Entities.Entities.PastilClubField.ClubPointSourceTypeEnum source,
            string sourceKey, double gross, double commission, double pastilDiscount, double paidItems,
            CancellationToken cancellationToken = default, string commissionSnapshotJson = null);
        Task ReduceProductOrderAsync(Entities.Entities.ProductOrder order, CancellationToken cancellationToken = default);
        Task SchoolReserveCompletedAsync(long userId, long reserveId, CancellationToken cancellationToken = default);
        Task SchoolReserveReversedAsync(long userId, long reserveId, CancellationToken cancellationToken = default);
        Task ProductOrderCompletedAsync(long userId, string orderId, CancellationToken cancellationToken = default);
        Task ProductOrderReversedAsync(long userId, string orderId, CancellationToken cancellationToken = default);
        Task PansionReserveCompletedAsync(long userId, long reserveId, CancellationToken cancellationToken = default);
        Task PansionReserveReversedAsync(long userId, long reserveId, CancellationToken cancellationToken = default);
        Task GroomerReserveCompletedAsync(long userId, long reserveId, CancellationToken cancellationToken = default);
        Task ClinicReserveCompletedAsync(long userId, long reserveId, CancellationToken cancellationToken = default);
        Task CoachReserveCompletedAsync(long userId, long reserveId, CancellationToken cancellationToken = default);
        Task PetProfileCompletedAsync(long userId, long userPetId, CancellationToken cancellationToken = default);
        Task MemoryCreatedAsync(long userId, long memoryId, DateTimeOffset memoryDate, CancellationToken cancellationToken = default);
        Task MemoryReversedAsync(long userId, long memoryId, DateTimeOffset memoryDate, CancellationToken cancellationToken = default);
        Task RegistrationReferralCompletedAsync(
            long newUserId,
            long referrerUserId,
            bool isBusinessReferral,
            CancellationToken cancellationToken = default);
    }
}
