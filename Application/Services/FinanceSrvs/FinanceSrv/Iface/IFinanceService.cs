using Application.Common.Dto.Result;
using Application.Services.FinanceSrvs.FinanceSrv.Dto;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.FinanceSrv.Iface
{
    public interface IFinanceService
    {
        FinanceSearchDto Search(FinanceInputDto dto);
        Task<BaseResultDto> UpdateStoreCommissionAsyncDto(FinanceStoreDto dto);
        Task<BaseResultDto> UpdatePansionCommissionAsyncDto(FinancePansionDto dto);
        Task<BaseResultDto> UpdateConsultationPackageCommissionAsyncDto(FinanceConsultationPackageDto dto);
    }
}
