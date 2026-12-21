using Application.Common.Dto.Result;
using Application.Services.ConsultationSrvs.ConsultationAdminSrv.Dto;
using Application.Services.ConsultationSrvs.ConsultationPackageSrv.Dto;
using Application.Services.VenueReservationSrv.Dto;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ConsultationSrvs.ConsultationAdminSrv.Iface
{
    public interface IConsultationAdminService
    {
        Task<BaseResultDto<ConsultationPurchaseAdminSearchDto>> SearchPurchasesAsync(ConsultationPurchaseAdminInputDto dto);
        Task<VenueReservationListPage> SearchVenueReservationsAsync(ConsultationPurchaseAdminInputDto dto, CancellationToken ct);
        Task<BaseResultDto<ConsultationPurchaseAdminVDto>> GetPurchaseAsync(long id);
        Task<BaseResultDto<ConsultationPurchaseAdminVDto>> ReassignChatAsync(long adminUserId, long id, ConsultationChatReassignDto dto);
        Task<BaseResultDto<List<ConsultationChatTransferVDto>>> GetChatTransfersAsync(long id);
        Task<BaseResultDto<List<ConsultationAdminMessageVDto>>> GetPurchaseMessagesAsync(long id);
        Task<BaseResultDto<List<ConsultationSessionSrv.Dto.ConsultationPetProfileVDto>>> GetPurchasePetsAsync(long id);
        Task<BaseResultDto<ConsultationPurchaseAdminSummaryDto>> GetPurchaseSummaryAsync(ConsultationPurchaseAdminInputDto dto);
        Task<BaseResultDto<List<ConsultationClinicAdminVDto>>> GetClinicsAsync(string q);
        Task<BaseResultDto<List<ConsultationPackageAdminVDto>>> GetClinicPackagesAsync(long providerId);

        Task<BaseResultDto<ConsultationPackageAdminVDto>> CreateClinicPackageAsync(long providerId, ConsultationPackageItemDto dto);
        Task<BaseResultDto<ConsultationPackageAdminVDto>> UpdateClinicPackageAsync(long providerId, ConsultationPackageItemDto dto);
        Task<BaseResultDto> DeleteClinicPackageAsync(long providerId, long id);

        Task<BaseResultDto<List<ConsultationVenueAdminVDto>>> GetVenuesAsync(string kind, string q);
        Task<BaseResultDto<List<ConsultationVenuePackageAdminVDto>>> GetVenuePackagesAsync(string kind, long venueId);
        Task<BaseResultDto> DeleteVenuePackageAsync(string kind, long venueId, long id);
        Task<BaseResultDto> ApproveVenuePackageAsync(string kind, long venueId, long id, bool approved);
    }
}
