using Application.Common.Dto.Result;
using Application.Services.ConsultationSrvs.ConsultationPurchaseSrv.Dto;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Services.ConsultationSrvs.ConsultationPurchaseSrv.Iface
{
    public interface IConsultationPurchaseService
    {
        Task<BaseResultDto> PurchaseAsync(long userId, ConsultationPurchaseCreateDto dto);

        Task<BaseResultDto<List<ConsultationPurchaseVDto>>> GetMineAsync(long userId);
        Task<BaseResultDto<ConsultationPurchaseVDto>> GetAsync(long userId, long id);

        Task<BaseResultDto> CancelAsync(long userId, long id);

        Task<BaseResultDto> AdminCancelAsync(long id, string reason);

        Task<BaseResultDto> AdminCompleteAsync(long id);

        Task<BaseResultDto> ReviewAsync(long userId, long id, ConsultationPurchaseReviewDto dto);

        Task<int> ExpireOverdueAsync();
    }

    public interface IConsultationPurchaseActivator
    {
        Task<BaseResultDto> ActivateAfterPaymentAsync(long purchaseId, long paymentId);
        Task<BaseResultDto> MarkPaymentFailedAsync(long purchaseId, long paymentId);
    }
}
