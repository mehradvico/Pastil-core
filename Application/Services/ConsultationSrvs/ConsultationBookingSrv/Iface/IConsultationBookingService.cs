using Application.Common.Dto.Result;
using Application.Services.ConsultationSrvs.ConsultationBookingSrv.Dto;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Services.ConsultationSrvs.ConsultationBookingSrv.Iface
{
    public interface IConsultationBookingService
    {
        Task<BaseResultDto<List<ConsultationAvailabilityWindowDto>>> GetAvailabilityAsync(ConsultationOwner owner);

        Task<BaseResultDto<List<ConsultationAvailabilityWindowDto>>> SaveAvailabilityAsync(ConsultationOwner owner, List<ConsultationAvailabilityWindowDto> windows);

        Task<BaseResultDto<ConsultationSlotsVDto>> GetSlotsAsync(long packageId, DateTime date);

        Task<BaseResultDto<ConsultationBookingDaysVDto>> GetDaysAsync(long packageId);

        Task<ConsultationBookingRules.SlotProblem> CheckSlotAsync(ConsultationOwner owner, int durationMinutes, DateTime start, DateTime now);

        Task<bool> UserHasOverlapAsync(long userId, DateTime start, DateTime end, DateTime now);
    }
}
