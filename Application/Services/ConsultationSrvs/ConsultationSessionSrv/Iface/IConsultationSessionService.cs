using Application.Common.Dto.Result;
using Application.Services.ConsultationSrvs.ConsultationSessionSrv.Dto;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Services.ConsultationSrvs.ConsultationSessionSrv.Iface
{
    public interface IConsultationSessionService
    {
        Task<BaseResultDto<List<ConsultationAgentItemVDto>>> GetForAgentAsync(long agentUserId);

        Task<BaseResultDto<List<ConsultationPetProfileVDto>>> GetPetProfilesAsync(long agentUserId, long purchaseId);

        Task<BaseResultDto<ConsultationSessionInfoVDto>> StartAsync(long agentUserId, long purchaseId, ConsultationSessionStartDto dto = null);

        Task<BaseResultDto<ConsultationSessionInfoVDto>> EnterAsync(long agentUserId, long purchaseId);

        Task<BaseResultDto<ConsultationSessionInfoVDto>> CompleteAsync(long agentUserId, long purchaseId);

        Task<BaseResultDto<bool>> AssignAsync(long ownerUserId, long purchaseId, long? targetUserId);

        Task<BaseResultDto<List<ConsultationActiveWindowVDto>>> GetActiveWindowsAsync(long userId);

        Task<int> CompleteExpiredAsync();
    }
}
