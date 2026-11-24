using Application.Common.Dto.Result;
using Application.Services.Order.ShippingSrv.Dto;
using Application.Services.Order.ShippingSrv.Iface;
using Entities.Entities.ShippingField;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.ShippingSrv
{
    public class StoreClosedDateService : IStoreClosedDateService
    {
        private readonly IDataBaseContext _context;

        public StoreClosedDateService(IDataBaseContext context) => _context = context;

        public async Task<BaseResultDto<List<string>>> GetAsync(long storeId, DateTime from, DateTime to, CancellationToken cancellationToken = default)
        {
            if (storeId <= 0 || to.Date < from.Date || (to.Date - from.Date).TotalDays > StoreClosedDateRules.CalendarHorizonDays)
                return new BaseResultDto<List<string>>(false, Resource.Notification.InvalidData, null);
            if (!await _context.Stores.AsNoTracking().AnyAsync(store => store.Id == storeId && !store.Deleted, cancellationToken))
                return new BaseResultDto<List<string>>(false, Resource.Notification.NothingFound, null);
            var dates = await _context.StoreClosedDates.AsNoTracking()
                .Where(item => item.StoreId == storeId && item.Date >= from.Date && item.Date <= to.Date)
                .OrderBy(item => item.Date)
                .Select(item => item.Date)
                .ToListAsync(cancellationToken);
            return new BaseResultDto<List<string>>(true,
                dates.Select(date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList());
        }

        public Task<bool> IsClosedAsync(long storeId, DateTime date, CancellationToken cancellationToken = default) =>
            _context.StoreClosedDates.AsNoTracking()
                .AnyAsync(item => item.StoreId == storeId && item.Date == date.Date, cancellationToken);

        public async Task<BaseResultDto> ChangeAsync(long storeId, StoreClosedDateChangeDto change, CancellationToken cancellationToken = default)
        {
            var today = StoreClosedDateRules.TehranToday(DateTime.UtcNow);
            if (storeId <= 0 || change?.Dates == null || change.Dates.Count < 1 ||
                change.Dates.Count > StoreClosedDateRules.MaxBatchDates)
                return new BaseResultDto(false, Resource.Notification.InvalidData);
            var dates = new List<DateTime>();
            foreach (var text in change.Dates)
            {
                if (!StoreClosedDateRules.TryParse(text, out var date) || !StoreClosedDateRules.CanChange(date, today))
                    return new BaseResultDto(false, Resource.Notification.InvalidData);
                dates.Add(date);
            }
            dates = dates.Distinct().OrderBy(date => date).ToList();
            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            if (!await _context.Stores.AnyAsync(store => store.Id == storeId && !store.Deleted, cancellationToken))
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            if (change.Closed)
            {
                // حتی سفارش در انتظار پرداخت ممکن است بعداً پرداخت شود؛ تاریخ قول‌داده‌شده را تغییر نده.
                var hasCommittedOrder = await _context.ProductOrderStores.AsNoTracking()
                    .AnyAsync(item => item.StoreId == storeId && item.ShippingSlotDate.HasValue &&
                        dates.Contains(item.ShippingSlotDate.Value) && !item.Deleted &&
                        !item.ProductOrder.Deleted &&
                        item.ProductOrder.CancelledDate == null, cancellationToken);
                if (hasCommittedOrder)
                    return new BaseResultDto(false, "برای یکی از این روزها سفارش ثبت شده یا در حال پرداخت است؛ ابتدا سفارش را تعیین‌تکلیف کنید.");
            }

            var existing = await _context.StoreClosedDates
                .Where(item => item.StoreId == storeId && dates.Contains(item.Date))
                .ToListAsync(cancellationToken);
            if (change.Closed)
            {
                var present = existing.Select(item => item.Date).ToHashSet();
                await _context.StoreClosedDates.AddRangeAsync(
                    dates.Where(date => !present.Contains(date)).Select(date => new StoreClosedDate { StoreId = storeId, Date = date }),
                    cancellationToken);
            }
            else
                _context.StoreClosedDates.RemoveRange(existing);

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new BaseResultDto(true, Resource.Notification.Success);
        }
    }
}
