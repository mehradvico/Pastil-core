using Application.Common.Dto.Result;
using Application.Services.Order.ShippingSrv.Dto;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.ShippingSrv.Iface
{
    public interface IStoreWorkingHourService
    {
        Task<BaseResultDto<List<StoreWorkingHourDto>>> GetAsync(long storeId, CancellationToken cancellationToken = default);

        /// <summary>کل هفته را جایگزین می‌کند؛ لیست خالی = حذف محدودیت ساعت کاری.</summary>
        Task<BaseResultDto> SaveAsync(long storeId, List<StoreWorkingHourDto> hours, CancellationToken cancellationToken = default);

        /// <summary>فروشگاه‌های مجاز برای اکسپرس در این لحظه، قابل استفاده در کوئری اقلام یا سفارش.</summary>
        IQueryable<long> ExpressAvailableStoreIds(DateTime nowUtc);
    }
}
