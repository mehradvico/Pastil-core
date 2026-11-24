using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.ServiceCatalogSrvs.ExpertiseSrv.Dto;
using Entities.Entities.ServiceCatalogField;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Application.Services.ServiceCatalogSrvs.ExpertiseSrv.Iface
{
    public interface IExpertiseService : ICommonSrv<Expertise, ExpertiseDto>
    {
        ExpertiseSearchDto Search(ExpertiseInputDto dto);
        Task<List<ExpertiseGroupDto>> GroupsAsync();
        Task<BaseResultDto<ExpertiseVDto>> FindAsyncVDto(long id);
        Task<BaseResultDto<ExpertiseDto>> InsertValidatedAsync(ExpertiseDto dto);
        Task<BaseResultDto> UpdateValidatedAsync(ExpertiseDto dto);
        Task<BaseResultDto> DeleteValidatedAsync(long id);
    }
}
