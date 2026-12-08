using Application.Common.Dto.Result;
using Application.Services.CommonSrv.SearchSrv.Dto;
using Application.Services.ConsultationSrvs.ConsultationPackageSrv.Dto;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Services.ConsultationSrvs.ConsultationPackageSrv.Iface
{
    public interface IConsultationPackageService
    {
        Task<BaseResultDto<List<ConsultationPackageItemDto>>> GetListAsync(ConsultationOwner owner);

        Task<BaseResultDto<ConsultationPackageItemDto>> CreateAsync(ConsultationOwner owner, ConsultationPackageItemDto dto);

        Task<BaseResultDto<ConsultationPackageItemDto>> UpdateAsync(ConsultationOwner owner, ConsultationPackageItemDto dto);

        Task<BaseResultDto> DeleteAsync(ConsultationOwner owner, long id);

        Task<BaseResultDto<List<ConsultationPackagePublicVDto>>> GetPublicAsync(ConsultationOwner owner);

        Task<List<SearchConsultationPackageDto>> SearchMinAsync(SearchRequestDto request);
    }
}
