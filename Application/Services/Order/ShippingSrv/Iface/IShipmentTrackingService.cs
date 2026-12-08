using Application.Common.Dto.Result;
using Application.Services.Order.ShippingSrv.Dto;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.ShippingSrv.Iface
{
    public interface IShipmentTrackingService
    {
        Task<BaseResultDto<List<ShipmentTrackingVDto>>> GetForCustomerAsync(
            long userId,
            string orderIdOrCode,
            CancellationToken cancellationToken = default);

        Task<BaseResultDto<ShipmentTrackingVDto>> GetForStoreAsync(
            long storeId,
            long productOrderStoreId,
            CancellationToken cancellationToken = default);
    }
}
