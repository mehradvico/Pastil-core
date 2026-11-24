using Application.Common.Dto.Result;
using Application.Services.Order.ShippingSrv.Dto;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.ShippingSrv.Iface
{
    public interface IStoreClosedDateService
    {
        Task<BaseResultDto<List<string>>> GetAsync(long storeId, DateTime from, DateTime to, CancellationToken cancellationToken = default);
        Task<BaseResultDto> ChangeAsync(long storeId, StoreClosedDateChangeDto change, CancellationToken cancellationToken = default);
        Task<bool> IsClosedAsync(long storeId, DateTime date, CancellationToken cancellationToken = default);
    }
}
