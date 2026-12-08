using Application.Common.Dto.Result;
using Application.Services.ReservationCancellationSrv;
using Application.Services.PansionSrvs.PansionReserveSrv.Dto;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.PansionSrvs.PansionReserveSrv.Iface
{
    public interface IPansionReserveApprovalService
    {
        Task<BaseResultDto> ApproveAsync(long reserveId, long? ownerUserId, CancellationToken cancellationToken = default);
        Task<BaseResultDto> RejectAsync(long reserveId, string reason, long? ownerUserId, CancellationToken cancellationToken = default);

        Task<BaseResultDto> CancelByOwnerAsync(long reserveId, string reason, long? ownerUserId, CancellationToken cancellationToken = default, CancellationApproval approval = null);

        Task ExpireOverdueAsync(CancellationToken cancellationToken = default);
    }
}
