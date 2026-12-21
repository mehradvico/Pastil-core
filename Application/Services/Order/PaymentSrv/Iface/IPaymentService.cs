using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.Order.PaymentSrv.Dto;
using Application.Services.TripSrv.TripSrv.Dto;
using Entities.Entities;
using System;
using System.Threading.Tasks;

namespace Application.Services.Order.PaymentSrv.Iface
{
    public interface IPaymentService : ICommonSrv<Payment, PaymentDto>
    {
        Task<Payment> FindAsync(long id);
        BaseSearchDto<PaymentVDto> Search(PaymentInputDto baseSearchDto);
        Task<BaseResultDto> StartPayment(PaymentStartDto dto);
        Task<BaseResultDto> InsertTripPaymentAsyncDto(PaymentStartDto dto);
        Task<BaseResultDto<TripCheckoutQuote>> QuoteTripCheckoutAsync(TripCheckoutRequest request, long userId);
        Task<BaseResultDto<TripCheckoutStatus>> StartTripCheckoutAsync(TripCheckoutStartRequest request, long userId);
        Task<BaseResultDto<TripCheckoutStatus>> GetTripCheckoutAsync(Guid checkoutId, long userId);
        Task<BaseResultDto> InsertWalletPaymentAsyncDto(PaymentStartDto dto);
        Task<BaseResultDto> InsertCargoPaymentAsyncDto(PaymentStartDto dto);
        Task<BaseResultDto> InsertPansionReservePaymentAsyncDto(PaymentStartDto dto);
        Task<BaseResultDto> InsertGroomerReservePaymentAsyncDto(PaymentStartDto dto);
        Task<BaseResultDto> InsertClinicReservePaymentAsyncDto(PaymentStartDto dto);
        Task<BaseResultDto> InsertCoachReservePaymentAsyncDto(PaymentStartDto dto);
        Task<BaseResultDto> InsertSchoolReservePaymentAsyncDto(PaymentStartDto dto);
        Task<BaseResultDto<ManualPaymentVDto>> InsertManualPaymentAsync(ManualPaymentDto dto);
        Task<BaseResultDto<PaymentDto>> CallbackPayment(long paymentId, string callbackToken);
        Task<int> ReconcileUnconfirmedAsync();
    }
}

