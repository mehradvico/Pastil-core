using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Services.Content.CargoSrv.Dto;
using Application.Services.TripSrv.TripSrv.Dto;
using Entities.Entities;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Services.TripSrv.TripSrv.Iface
{
    public interface ITripService : ICommonSrv<Trip, TripDto>
    {

        TripSearchDto Search(TripInputDto baseSearchDto);
        Task<BaseResultDto<ManualPayTripDto>> ManualTripPaymentAsync(ManualPayTripDto dto);
        Task<BaseResultDto<TripVDto>> FindAsyncVDto(long id);
        Task<BaseResultDto> InsertOrUpdateAsync(TripDto dto);
        Task<BaseResultDto<TripVDto>> GetUserCurrentTrip(long userId);
        Task<BaseResultDto<TripVDto>> GetDriverCurrentTrip(long driverId);
        Task<BaseResultDto<TripVDto>> GetTripForDriverAsync(long id, long driverId);
        Task<BaseResultDto> TripPaymentCallback(long? tripId, bool fromWallet = false);
        Task<BaseResultDto<TripDriverChangeStatusDto>> UpdateTripDriverStatusAsync(TripDriverChangeStatusDto dto);
        Task<BaseResultDto<TripShareDto>> UpdateTripShareAsync(TripShareDto dto);
        Task<BaseResultDto<TripAdminChooseDriverDto>> ChooseDriverAsync(TripAdminChooseDriverDto dto);
        Task<BaseResultDto<TripChangeStatusDto>> TripChangeStatusAsync(TripChangeStatusDto dto);
        Task<BaseResultDto<int>> AdminCancelPetResanServiceAsync(TripAdminActionDto dto);
        Task<BaseResultDto<Application.Services.TripSrv.PetResanServiceSrv.Dto.PetResanServiceBulkCancelResultDto>> AdminCancelPetResanServicesAsync(Application.Services.TripSrv.PetResanServiceSrv.Dto.PetResanServiceBulkCancelDto dto);
        Task<BaseResultDto<TripVDto>> AdminCancelAsync(TripAdminActionDto dto, Application.Common.Enumerable.TripCancelInitiatorEnum initiator = Application.Common.Enumerable.TripCancelInitiatorEnum.Admin);
        Task CancelLinkedTripForClinicReserveAsync(long clinicReserveId);
        Task CancelLinkedTripForPansionReserveAsync(long pansionReserveId);
        Task CancelLinkedTripForSchoolReserveAsync(long schoolReserveId);
        Task CancelLinkedTripForGroomerReserveAsync(long groomerReserveId);
        Task CancelLinkedTripForCoachReserveAsync(long coachReserveId);
        /// <summary>بعد از پرداخت موفق رزرو: سفر پت‌رسانِ همراه رزرو پرداخت‌شده و به راننده‌ها اعلام می‌شود.</summary>
        /// <summary>کاربر پت‌رسانِ همراه رزرو را قبل از پرداخت برداشت: سفرِ منتظر پرداخت بی‌صدا بسته می‌شود.</summary>
        Task<BaseResultDto> DiscardBundledTripAsync(Application.Common.Enumerable.PaymentCallbackTypeEnum type, long reserveId, long userId);
        Task<BaseResultDto> ConfirmBundledTripPaidAsync(Application.Common.Enumerable.PaymentCallbackTypeEnum type, long reserveId, bool fromWallet);
        Task<BaseResultDto<VenuePetResanDraft>> QuoteVenueTripAsync(PaymentCallbackTypeEnum type, long reserveId, long userId, long userPetId, System.DateTime appointmentAt, VenuePetResanRequest request);
        Task<BaseResultDto<long>> CreatePaidVenueTripAsync(PaymentCallbackTypeEnum type, long reserveId, long userId, VenuePetResanDraft draft);
        Task AnnouncePaidVenueTripAsync(long tripId);
        Task<BaseResultDto<TripVDto>> AdminCompleteAsync(TripAdminActionDto dto);
        Task<BaseResultDto<TripUserChangeStatusDto>> UpdateTripUserStatusAsync(TripUserChangeStatusDto dto);
        Task<BaseResultDto> SetRebateCodeAsyncDto(TripSetRebateCodeDto dto);
        Task<BaseResultDto> SetWalletAsyncDto(TripSetWalletDto dto);
        Task<BaseResultDto> ClearRebateCodeAsync(long id);
        Task SyncDriverAcceptAsync();
        Task NotifyAdminForUnassignedTripsAsync();

        // پت‌رسان — مراحل ریز پیشرفت سفر
        Task<BaseResultDto<TripVDto>> AdvanceTripProgressAsync(long tripId, long driverId, TripProgressStageEnum targetStage);
        Task<BaseResultDto<TripLiveDto>> GetLiveForUserAsync(long tripId, long userId);
        Task<BaseResultDto<TripLiveDto>> GetLiveForDriverAsync(long tripId, long driverId);

        // پت‌رسان — حالت دو: سفر متصل به رزرو
        Task<BaseResultDto<TripDto>> CreateReservationLinkedTripForPansionAsync(TripPansionReservationCreateDto dto, long userId);
        Task<BaseResultDto<TripVDto>> GetTripForPansionReservationAsync(long pansionReserveId, long userId);
        Task<BaseResultDto<TripDto>> CreateReservationLinkedTripForClinicAsync(TripClinicReservationCreateDto dto, long userId);
        Task<BaseResultDto<TripVDto>> GetTripForClinicReservationAsync(long clinicReserveId, long userId);
        Task<BaseResultDto<TripDto>> CreateReservationLinkedTripForGroomerAsync(TripGroomerReservationCreateDto dto, long userId);
        Task<BaseResultDto<TripVDto>> GetTripForGroomerReservationAsync(long groomerReserveId, long userId);
        Task<BaseResultDto<TripDto>> CreateReservationLinkedTripForCoachAsync(TripCoachReservationCreateDto dto, long userId);
        Task<BaseResultDto<TripVDto>> GetTripForCoachReservationAsync(long coachReserveId, long userId);
        Task<BaseResultDto<TripDto>> CreateReservationLinkedTripForSchoolAsync(TripSchoolReservationCreateDto dto, long userId);
        Task<BaseResultDto<TripVDto>> GetTripForSchoolReservationAsync(long schoolReserveId, long userId);
        Task GeneratePetResanServiceTripsAsync();
        Task SendPetResanWalletTopUpRemindersAsync();
        // بعد از ثبت یک سرویس هفتگی: اگر job روزانه‌ی امروز قبلاً اجرا شده، نوبت‌های فردای همین سرویس همان لحظه ساخته می‌شود
        // (وگرنه تا job فردا که فقط «پس‌فردا» را می‌سازد از دست می‌رفت). تعداد نوبت‌های ساخته‌شده را برمی‌گرداند.
        Task<int> GeneratePetResanServiceTripsForNewServiceAsync(long serviceId);
        Task DispatchScheduledTripsAsync();
        Task AutoCancelUnassignedTripsAsync();
        Task<BaseResultDto<TripVDto>> RequestAdminDriverSelectionAsync(long tripId, long userId);

        // پت‌رسان — حالت سه: سفر تاریخ‌دار (نه لحظه‌ای، نه متصل به رزرو)
        Task<BaseResultDto<TripDto>> CreateScheduledTripAsync(TripScheduledCreateDto dto, long userId);

        // پت‌رسان — نقشه‌ی زنده‌ی ادمین
        Task<BaseResultDto<List<TripAdminLiveDto>>> GetActiveTripsForAdminAsync();

        // پت‌رسان — Broadcast سفر لحظه‌ای به همه‌ی راننده‌ها
        Task<BaseResultDto<List<TripVDto>>> GetAvailableTripsForDriverAsync(long driverId);
        Task<BaseResultDto<TripVDto>> CancelByDriverAsync(TripDriverCancelDto dto, long driverId);
        Task<BaseResultDto<TripVDto>> CancelByUserAsync(TripUserCancelDto dto, long userId);

        // پت‌رسان — سفرهای رزروشده/سرویسِ پیشِ‌روی راننده + یادآوری ۳۰ دقیقه‌ی مانده
        Task<BaseResultDto<List<TripVDto>>> GetUpcomingTripsForDriverAsync(long driverId);
        Task SendUpcomingTripReminderPushAsync();
    }
}
