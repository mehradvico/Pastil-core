using Application.Common.Dto.Result;
using Application.Services.PrescriptionSrv.Dto;
using System.Threading.Tasks;

namespace Application.Services.PrescriptionSrv.Iface
{
    public interface IOnlinePrescriptionService
    {
        Task<BaseResultDto<PrescriptionVDto>> UpsertAsync(long userId, PrescriptionUpsertDto dto);
        Task<BaseResultDto<PrescriptionVDto>> GetForProviderAsync(long userId, PrescriptionTargetDto target);
        Task<BaseResultDto<PrescriptionVDto>> GetForBookerAsync(long userId, PrescriptionTargetDto target);
    }
}
