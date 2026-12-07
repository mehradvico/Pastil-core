using Application.Common.Dto.Result;
using Application.Services.Order.ShippingSrv.Dto;
using Application.Services.Order.ShippingSrv.Iface;
using Entities.Entities.ShippingField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.ShippingSrv
{
    // ساعت کاری هفتگی و بازهٔ پذیرش سفارش اکسپرس هر فروشگاه
    public class StoreWorkingHourService : IStoreWorkingHourService
    {
        private readonly IDataBaseContext _context;
        private readonly ShippingExpressOptions _express;

        public StoreWorkingHourService(IDataBaseContext context, IOptions<ShippingOptions> options)
        {
            _context = context;
            _express = options.Value.Express;
        }

        public async Task<BaseResultDto<List<StoreWorkingHourDto>>> GetAsync(long storeId, CancellationToken cancellationToken = default)
        {
            var rows = await _context.StoreWorkingHours.AsNoTracking()
                .Where(item => item.StoreId == storeId)
                .ToListAsync(cancellationToken);
            var list = rows
                // ترتیب هفته‌ی ایرانی: شنبه اول
                .OrderBy(item => ((int)item.DayOfWeek + 1) % 7)
                .Select(item => new StoreWorkingHourDto
                {
                    DayOfWeek = item.DayOfWeek,
                    OpenTime = ShippingSlotRules.FormatTime(item.OpenTime),
                    CloseTime = ShippingSlotRules.FormatTime(item.CloseTime)
                })
                .ToList();
            return new BaseResultDto<List<StoreWorkingHourDto>>(true, list);
        }

        public async Task<BaseResultDto> SaveAsync(long storeId, List<StoreWorkingHourDto> hours, CancellationToken cancellationToken = default)
        {
            if (!await _context.Stores.AnyAsync(item => item.Id == storeId && !item.Deleted, cancellationToken))
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            hours ??= new List<StoreWorkingHourDto>();
            var parsed = new List<StoreWorkingHour>();
            foreach (var hour in hours)
            {
                if (!Enum.IsDefined(typeof(DayOfWeek), hour.DayOfWeek) ||
                    !ShippingSlotRules.TryParseTime(hour.OpenTime, out var open) ||
                    !ShippingSlotRules.TryParseTime(hour.CloseTime, out var close) ||
                    close <= open ||
                    parsed.Any(item => item.DayOfWeek == hour.DayOfWeek))
                    return new BaseResultDto(false, Resource.Notification.StoreWorkingHoursInvalid);

                parsed.Add(new StoreWorkingHour { StoreId = storeId, DayOfWeek = hour.DayOfWeek, OpenTime = open, CloseTime = close });
            }

            var existing = await _context.StoreWorkingHours
                .Where(item => item.StoreId == storeId)
                .ToListAsync(cancellationToken);
            _context.StoreWorkingHours.RemoveRange(existing);
            await _context.StoreWorkingHours.AddRangeAsync(parsed, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            return new BaseResultDto(true, Resource.Notification.Success);
        }

        public IQueryable<long> ExpressAvailableStoreIds(DateTime nowUtc)
        {
            var stores = _context.Stores.AsNoTracking();
            if (!_express.Enabled)
                return stores.Where(store => false).Select(store => store.Id);

            var local = ShippingSlotRules.ToTehran(nowUtc);
            // مقایسهٔ یک ساعت جلوتر معادل بازهٔ [شروع − ۱ ساعت، پایان − ۱ ساعت) است و پیش‌گشایشِ شب قبل را هم پوشش می‌دهد.
            var workingTime = local.AddHours(1);
            var today = local.Date;
            var workingDate = workingTime.Date;
            var day = workingTime.DayOfWeek;
            var timeOfDay = workingTime.TimeOfDay;
            var allowFallback = ShippingExpressRules.IsOpen(nowUtc, _express.OpenTime, _express.CloseTime);

            var closedDates = _context.StoreClosedDates.AsNoTracking();
            var weeklyHours = _context.StoreWorkingHours.AsNoTracking();
            var scheduled = weeklyHours.Where(hour => hour.DayOfWeek == day && hour.OpenTime <= timeOfDay && timeOfDay < hour.CloseTime);
            if (workingDate != today)
                scheduled = scheduled.Where(hour => !closedDates.Any(date => date.StoreId == hour.StoreId && date.Date == workingDate));

            return stores
                .Where(store => store.Active && !store.Deleted && store.ExpressShippingEnabled
                    && !closedDates.Any(date => date.StoreId == store.Id && date.Date == today)
                    && (scheduled.Any(hour => hour.StoreId == store.Id)
                        || (allowFallback && !weeklyHours.Any(hour => hour.StoreId == store.Id))))
                .Select(store => store.Id);
        }
    }
}
