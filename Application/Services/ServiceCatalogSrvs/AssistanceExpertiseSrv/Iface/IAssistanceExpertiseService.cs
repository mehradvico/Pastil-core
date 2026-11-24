using Application.Common.Dto.Result;
using Application.Services.ServiceCatalogSrvs.AssistanceExpertiseSrv.Dto;
using System.Threading.Tasks;

namespace Application.Services.ServiceCatalogSrvs.AssistanceExpertiseSrv.Iface
{
    public interface IAssistanceExpertiseService
    {
        Task<BaseResultDto<AssistanceExpertiseVDto>> GetAsync(long assistanceId);
        Task<BaseResultDto<AssistanceExpertiseVDto>> SaveAsync(AssistanceExpertiseDto dto);
    }
}
