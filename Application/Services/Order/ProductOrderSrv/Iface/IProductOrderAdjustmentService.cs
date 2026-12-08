using Application.Common.Dto.Result;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.ProductOrderSrv.Iface
{
    public interface IProductOrderAdjustmentService
    {
        Task<BaseResultDto> CancelOrderAsync(string orderId, OrderAdjustActor actor, long storeId, string reason,
            CancellationToken cancellationToken = default);

        Task<BaseResultDto> AdjustItemAsync(long productOrderItemId, int newCount, OrderAdjustActor actor, long storeId, string reason,
            CancellationToken cancellationToken = default);
    }
}
