using Application.Common.Dto.Result;
using Application.Services.PastilClubSrvs.PointEventSrv.Dto;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Application.Services.PastilClubSrvs.PointSrv.Dto;
using Application.Services.PastilClubSrvs.LoyaltySrv;
using Entities.Entities.PastilClubField;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.PastilClubSrvs.PointEventSrv
{
    public class ClubPointIntegrationService : IClubPointIntegrationService
    {
        private readonly IClubPointEventService _clubPointEventService;
        private readonly ILogger<ClubPointIntegrationService> _logger;
        private readonly IClubLoyaltyService _loyalty;

        public ClubPointIntegrationService(
            IClubPointEventService clubPointEventService,
            ILogger<ClubPointIntegrationService> logger, IClubLoyaltyService loyalty)
        {
            _clubPointEventService = clubPointEventService;
            _logger = logger;
            _loyalty = loyalty;
        }

        public Task CapturePaymentAsync(long userId, ClubPointSourceTypeEnum source, string sourceKey,
            double gross, double commission, double pastilDiscount, double paidItems,
            CancellationToken cancellationToken = default, string commissionSnapshotJson = null) =>
            _loyalty.CapturePaymentAsync(userId, source, sourceKey, gross, commission, pastilDiscount, paidItems, cancellationToken, commissionSnapshotJson);

        public Task ReduceProductOrderAsync(Entities.Entities.ProductOrder order, CancellationToken cancellationToken = default) =>
            _loyalty.ReduceProductOrderAsync(order, cancellationToken);

        public Task SchoolReserveCompletedAsync(long userId, long reserveId, CancellationToken cancellationToken = default) =>
            AwardSafeAsync(Create(userId, ClubPointEventTypeEnum.SchoolReservationCompleted, ClubPointSourceTypeEnum.SchoolReservation,
                reserveId, reserveId.ToString(), "امتیاز درصدی تکمیل رزرو مدرسه"), cancellationToken);

        public Task SchoolReserveReversedAsync(long userId, long reserveId, CancellationToken cancellationToken = default) =>
            ReverseSafeAsync(Create(userId, ClubPointEventTypeEnum.SchoolReservationCompleted, ClubPointSourceTypeEnum.SchoolReservation,
                reserveId, reserveId.ToString(), "برگشت امتیاز رزرو مدرسه"), cancellationToken);

        public Task ProductOrderCompletedAsync(long userId, string orderId, CancellationToken cancellationToken = default) =>
            AwardSafeAsync(Create(
                userId,
                ClubPointEventTypeEnum.ProductOrderCompleted,
                ClubPointSourceTypeEnum.ProductOrder,
                ParseId(orderId),
                orderId,
                string.Format(Resource.Notification.ClubPointOrderCompletedDescription, orderId)), cancellationToken);

        public Task ProductOrderReversedAsync(long userId, string orderId, CancellationToken cancellationToken = default) =>
            ReverseSafeAsync(Create(
                userId,
                ClubPointEventTypeEnum.ProductOrderCompleted,
                ClubPointSourceTypeEnum.ProductOrder,
                ParseId(orderId),
                orderId,
                string.Format(Resource.Notification.ClubPointOrderReversedDescription, orderId)), cancellationToken);



        public Task PansionReserveCompletedAsync(long userId, long reserveId, CancellationToken cancellationToken = default) =>
            AwardSafeAsync(Create(userId, ClubPointEventTypeEnum.PansionReservationCompleted,
                ClubPointSourceTypeEnum.PansionReservation, reserveId, reserveId.ToString(),
                string.Format(Resource.Notification.ClubPointPansionReserveCompletedDescription, reserveId)), cancellationToken);

        public Task GroomerReserveCompletedAsync(long userId, long reserveId, CancellationToken cancellationToken = default) =>
            AwardSafeAsync(Create(userId, ClubPointEventTypeEnum.GroomerReservationCompleted,
                ClubPointSourceTypeEnum.GroomerReservation, reserveId, reserveId.ToString(),
                string.Format(Resource.Notification.ClubPointGroomerReserveCompletedDescription, reserveId)), cancellationToken);

        public Task ClinicReserveCompletedAsync(long userId, long reserveId, CancellationToken cancellationToken = default) =>
            AwardSafeAsync(Create(userId, ClubPointEventTypeEnum.ClinicReservationCompleted,
                ClubPointSourceTypeEnum.ClinicReservation, reserveId, reserveId.ToString(),
                string.Format(Resource.Notification.ClubPointClinicReserveCompletedDescription, reserveId)), cancellationToken);
        public Task CoachReserveCompletedAsync(long userId, long reserveId, CancellationToken cancellationToken = default) =>
            AwardSafeAsync(Create(userId, ClubPointEventTypeEnum.CoachReservationCompleted,
                ClubPointSourceTypeEnum.CoachReservation, reserveId, reserveId.ToString(),
                string.Format(Resource.Notification.ClubPointCoachReserveCompletedDescription, reserveId)), cancellationToken);

        public Task PansionReserveReversedAsync(long userId, long reserveId, CancellationToken cancellationToken = default) =>
            ReverseSafeAsync(Create(userId, ClubPointEventTypeEnum.PansionReservationCompleted,
                ClubPointSourceTypeEnum.PansionReservation, reserveId, reserveId.ToString(),
                string.Format(Resource.Notification.ClubPointPansionReserveReversedDescription, reserveId)), cancellationToken);

        public Task PetProfileCompletedAsync(long userId, long userPetId, CancellationToken cancellationToken = default) =>
            AwardSafeAsync(Create(userId, ClubPointEventTypeEnum.PetProfileCompleted,
                ClubPointSourceTypeEnum.PetProfile, userPetId, userPetId.ToString(),
                string.Format(Resource.Notification.ClubPointPetProfileCompletedDescription, userPetId)), cancellationToken);

        public Task MemoryCreatedAsync(
            long userId,
            long memoryId,
            DateTimeOffset memoryDate,
            CancellationToken cancellationToken = default) =>
            AwardSafeAsync(Create(userId, ClubPointEventTypeEnum.MemoryCreated,
                ClubPointSourceTypeEnum.Memory, memoryId, ClubPointEventKeyFactory.BuildMemorySourceKey(userId, memoryDate),
                string.Format(Resource.Notification.ClubPointMemoryCreatedDescription, memoryId)), cancellationToken);

        public Task MemoryReversedAsync(
            long userId,
            long memoryId,
            DateTimeOffset memoryDate,
            CancellationToken cancellationToken = default) =>
            ReverseSafeAsync(Create(userId, ClubPointEventTypeEnum.MemoryCreated,
                ClubPointSourceTypeEnum.Memory, memoryId, ClubPointEventKeyFactory.BuildMemorySourceKey(userId, memoryDate),
                string.Format(Resource.Notification.ClubPointMemoryReversedDescription, memoryId)), cancellationToken);

        // Signup only records attribution. The first completed paid order awards the referrer.
        public Task RegistrationReferralCompletedAsync(long newUserId, long referrerUserId,
            bool isBusinessReferral, CancellationToken cancellationToken = default) => Task.CompletedTask;

        private async Task AwardSafeAsync(ClubPointEventDto dto, CancellationToken cancellationToken)
        {
            await ExecuteSafeAsync(
                () => _clubPointEventService.AwardAsync(dto, cancellationToken),
                dto);
        }

        private async Task ReverseSafeAsync(ClubPointEventDto dto, CancellationToken cancellationToken)
        {
            await ExecuteSafeAsync(
                () => _clubPointEventService.ReverseAsync(dto, cancellationToken),
                dto);
        }

        private async Task ExecuteSafeAsync(
            Func<Task<BaseResultDto<ClubPointTransactionVDto>>> action,
            ClubPointEventDto dto)
        {
            try
            {
                var result = await action();
                if (!result.IsSuccess)
                {
                    _logger.LogWarning(
                        "Pastil Club point event was rejected. EventType: {EventType}, SourceKey: {SourceKey}",
                        dto.EventType,
                        dto.SourceKey);
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Pastil Club point event failed. EventType: {EventType}, SourceKey: {SourceKey}",
                    dto.EventType,
                    dto.SourceKey);
            }
        }

        private static ClubPointEventDto Create(
            long userId,
            ClubPointEventTypeEnum eventType,
            ClubPointSourceTypeEnum sourceType,
            long? sourceId,
            string sourceKey,
            string description)
        {
            return new ClubPointEventDto
            {
                UserId = userId,
                EventType = eventType,
                SourceType = sourceType,
                SourceId = sourceId,
                SourceKey = sourceKey,
                Description = description
            };
        }

        private static long? ParseId(string value) =>
            long.TryParse(value, out var id) ? id : null;

    }
}
