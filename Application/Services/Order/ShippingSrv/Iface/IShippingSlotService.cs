using Application.Common.Dto.Result;
using Application.Services.Order.ShippingSrv.Dto;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.ShippingSrv.Iface
{
    public interface IShippingSlotService
    {
        Task<BaseResultDto<List<ShippingSlotDayVDto>>> GetAvailableAsync(long storeId, CancellationToken cancellationToken = default);

        Task<BaseResultDto> ValidateSelectionAsync(long storeId, long slotId, DateTime date, CancellationToken cancellationToken = default);

        Task<BaseResultDto<List<ShippingSlotDto>>> GetAllAsync(CancellationToken cancellationToken = default);
        Task<BaseResultDto> SaveAsync(ShippingSlotDto dto, CancellationToken cancellationToken = default);
        Task<BaseResultDto> DeleteAsync(long id, CancellationToken cancellationToken = default);
    }
}
