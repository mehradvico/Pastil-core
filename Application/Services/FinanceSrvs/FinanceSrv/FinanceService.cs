using AngleSharp.Dom;
using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Services.FinanceSrvs.FinanceSrv.Dto;
using Application.Services.FinanceSrvs.FinanceSrv.Iface;
using Application.Services.PansionSrvs.PansionSrv.Dto;
using Application.Services.ProductSrvs.StoreSrv.Dto;
using AutoMapper;
using DocumentFormat.OpenXml.Vml.Office;
using Entities.Entities;
using Entities.Entities.PansionField;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using static Dapper.SqlMapper;

namespace Application.Services.FinanceSrvs.FinanceSrv
{
    public class FinanceService : IFinanceService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;

        public FinanceService(IDataBaseContext _context, IMapper mapper)
        {
            this._context = _context;
            this.mapper = mapper;
        }



        public FinanceSearchDto Search(FinanceInputDto dto)
        {
            var storesQ = _context.Stores.Where(s => !s.Deleted).AsQueryable();


            if (dto.Available.HasValue)
            {
                storesQ = storesQ.Where(s => s.Active == dto.Available);
            }

            if (!string.IsNullOrEmpty(dto.Q))
            {
                storesQ = storesQ.Where(s => s.Name.Contains(dto.Q));
            }

            switch (dto.SortBy)
            {
                case Common.Enumerable.SortEnum.New:
                    storesQ = storesQ.OrderByDescending(s => s.Id);
                    break;

                case Common.Enumerable.SortEnum.Old:
                    storesQ = storesQ.OrderBy(s => s.Id);
                    break;
            }
            if (dto.IsVenue == true) storesQ = Enumerable.Empty<Store>().AsQueryable();

            var storeIds = storesQ.Select(s => s.Id).ToList();

            var orderStats = _context.ProductOrderStores.Where(pos =>storeIds.Contains(pos.StoreId) && !pos.Deleted && !pos.ProductOrder.Deleted && pos.ProductOrder.IsPaid)
                .GroupBy(pos => pos.StoreId).Select(g => new
                {
                    StoreId = g.Key,
                    OrderCount = g.Select(x => x.ProductOrderId).Distinct().Count()
                }).ToList().ToDictionary(x => x.StoreId, x => x.OrderCount);

            var stores = storesQ.Select(s => mapper.Map<StoreFinanceVDto>(s)).ToList();

            foreach (var s in stores)
            {
                s.OrderCount = orderStats.TryGetValue(s.Id, out var cnt) ? cnt : 0;
            }

            if (dto.HasCommission.HasValue)
            {
                stores = dto.HasCommission.Value? stores.Where(s => s.CommissionPercent != 0).ToList() : stores.Where(s => s.CommissionPercent == 0).ToList();
            }

            var venues = dto.IsVenue == false ? new System.Collections.Generic.List<FinanceVenueVDto>() : BuildVenues(dto);
            return new FinanceSearchDto { Stores = stores, Venues = venues };
        }

        private System.Collections.Generic.List<FinanceVenueVDto> BuildVenues(FinanceInputDto dto)
        {
            var kind = (dto.VenueKind ?? string.Empty).Trim().ToLowerInvariant();
            bool Wants(string k) => kind.Length == 0 || kind == k;
            var q = string.IsNullOrWhiteSpace(dto.Q) ? null : dto.Q.Trim();
            var venues = new System.Collections.Generic.List<FinanceVenueVDto>();
            var onlineReservations = _context.ConsultationPurchases.Where(r =>
                r.Status == (int)ConsultationPurchaseStatusEnum.Paid ||
                r.Status == (int)ConsultationPurchaseStatusEnum.Active ||
                r.Status == (int)ConsultationPurchaseStatusEnum.Completed);

            if (Wants("clinic"))
            {
                var counts = _context.ClinicReserves.Where(r => r.IsReserved && !r.IsCancel)
                    .Select(r => r.ClinicId)
                    .Concat(onlineReservations.Where(r => r.ClinicId.HasValue).Select(r => r.ClinicId.Value))
                    .GroupBy(id => id).Select(g => new { g.Key, Count = g.Count() }).ToDictionary(x => x.Key, x => x.Count);
                venues.AddRange(_context.Clinics.Where(c => !c.Deleted && (q == null || c.Name.Contains(q)))
                    .Select(c => new FinanceVenueVDto { Kind = "clinic", Id = c.Id, Name = c.Name, PictureUrl = c.Picture != null ? c.Picture.Url : null, Active = c.Active, CommissionPercent = (decimal)c.CommissionPercent })
                    .ToList()
                    .Select(v => { v.ReserveCount = counts.TryGetValue(v.Id, out var n) ? n : 0; v.HasCommission = v.CommissionPercent > 0; return v; }));
            }

            if (Wants("coach"))
            {
                var counts = _context.CoachReserves.Where(r => r.IsReserved && !r.IsCancel)
                    .Select(r => r.CoachId)
                    .Concat(onlineReservations.Where(r => r.CoachId.HasValue).Select(r => r.CoachId.Value))
                    .GroupBy(id => id).Select(g => new { g.Key, Count = g.Count() }).ToDictionary(x => x.Key, x => x.Count);
                venues.AddRange(_context.Coaches.Where(c => !c.Deleted && (q == null || c.Name.Contains(q)))
                    .Select(c => new FinanceVenueVDto { Kind = "coach", Id = c.Id, Name = c.Name, PictureUrl = c.Picture != null ? c.Picture.Url : null, Active = c.Active, CommissionPercent = (decimal)c.CommissionPercent })
                    .ToList()
                    .Select(v => { v.ReserveCount = counts.TryGetValue(v.Id, out var n) ? n : 0; v.HasCommission = v.CommissionPercent > 0; return v; }));
            }

            if (Wants("groomer"))
            {
                var counts = _context.GroomerReserves.Where(r => r.IsReserved && !r.IsCancel)
                    .GroupBy(r => r.GroomerId).Select(g => new { g.Key, Count = g.Count() }).ToDictionary(x => x.Key, x => x.Count);
                venues.AddRange(_context.Groomers.Where(c => !c.Deleted && (q == null || c.Name.Contains(q)))
                    .Select(c => new FinanceVenueVDto { Kind = "groomer", Id = c.Id, Name = c.Name, PictureUrl = c.Picture != null ? c.Picture.Url : null, Active = c.Active, CommissionPercent = (decimal)c.CommissionPercent })
                    .ToList()
                    .Select(v => { v.ReserveCount = counts.TryGetValue(v.Id, out var n) ? n : 0; v.HasCommission = v.CommissionPercent > 0; return v; }));
            }

            if (Wants("pansion"))
            {
                var counts = _context.PansionReserves.Where(r => r.IsReserved && !r.IsCancel)
                    .GroupBy(r => r.PansionId).Select(g => new { g.Key, Count = g.Count() }).ToDictionary(x => x.Key, x => x.Count);
                venues.AddRange(_context.Pansions.Where(p => !p.Deleted && (q == null || p.Name.Contains(q)))
                    .Select(p => new FinanceVenueVDto { Kind = "pansion", Id = p.Id, Name = p.Name, PictureUrl = p.Picture != null ? p.Picture.Url : null, Active = p.Active, CommissionPercent = p.CommissionPercent, DailyCommissionPercent = p.DailyCommissionPercent, HourlyCommissionPercent = p.HourlyCommissionPercent,
                        HasCommission = p.CommissionPercent > 0 ||
                            (p.IsDaycare != false && p.HourlyCommissionPercent > 0) ||
                            (p.IsDaycare != true && p.DailyCommissionPercent > 0) })
                    .ToList()
                    .Select(v => { v.ReserveCount = counts.TryGetValue(v.Id, out var n) ? n : 0; return v; }));
            }

            if (Wants("school"))
            {
                var courses = _context.SchoolCourses.Where(c => !c.Deleted)
                    .GroupBy(c => c.SchoolId).Select(g => new { g.Key, Total = g.Count(), With = g.Count(c => c.CommissionPercent > 0) }).ToDictionary(x => x.Key);
                var counts = (from r in _context.SchoolReserves
                              join c in _context.SchoolCourses on r.SchoolCourseId equals c.Id
                              where r.IsReserved && !r.IsCancel
                              group r by c.SchoolId into g
                              select new { g.Key, Count = g.Count() }).ToDictionary(x => x.Key, x => x.Count);
                venues.AddRange(_context.Schools.Where(s => !s.Deleted && (q == null || s.Name.Contains(q)))
                    .Select(s => new FinanceVenueVDto { Kind = "school", Id = s.Id, Name = s.Name, PictureUrl = s.Picture != null ? s.Picture.Url : null, Active = s.Active, CommissionPercent = s.CommissionPercent })
                    .ToList()
                    .Select(v =>
                    {
                        if (courses.TryGetValue(v.Id, out var c)) { v.CourseCount = c.Total; v.CoursesWithCommissionCount = c.With; }
                        v.HasCommission = v.CommissionPercent > 0 || (v.CourseCount > 0 && v.CourseCount == v.CoursesWithCommissionCount);
                        v.ReserveCount = counts.TryGetValue(v.Id, out var n) ? n : 0;
                        return v;
                    }));
            }

            System.Collections.Generic.IEnumerable<FinanceVenueVDto> result = venues;
            if (dto.Available.HasValue) result = result.Where(v => v.Active == dto.Available.Value);
            if (dto.HasCommission.HasValue) result = result.Where(v => v.HasCommission == dto.HasCommission.Value);
            result = dto.SortBy == Common.Enumerable.SortEnum.Old
                ? result.OrderBy(v => v.Kind).ThenBy(v => v.Id)
                : result.OrderByDescending(v => v.ReserveCount).ThenBy(v => v.Name);
            return result.ToList();
        }




        public async Task<BaseResultDto> UpdateStoreCommissionAsyncDto(FinanceStoreDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<FinanceStoreDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                    return modelCheker;

                var item = await _context.Stores.FirstOrDefaultAsync(x => x.Id == dto.StoreId && !x.Deleted);

                if (item == null)
                    return new BaseResultDto(isSuccess: false, val: Resource.Notification.NothingFound);

                var now = DiscountCalendar.Now;
                var maxPastilDiscount = await _context.Discounts.AsNoTracking()
                    .Where(d => d.StoreId == item.Id && d.FundedByPastil && d.Active && !d.Deleted && (d.EndDate == null || d.EndDate > now))
                    .Select(d => (int?)d.Percent).MaxAsync() ?? 0;
                if (maxPastilDiscount > dto.CommissionPercent)
                    return new BaseResultDto(false, string.Format(System.Globalization.CultureInfo.InvariantCulture, Resource.Notification.StoreCommissionBelowPastilDiscount, maxPastilDiscount));

                item.CommissionPercent = dto.CommissionPercent;

                _context.Stores.Update(item);
                await _context.SaveChangesAsync();
                return new BaseResultDto(true);
            }
            catch (Exception ex)
            {
                return new BaseResultDto(false, Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex));
            }
        }




        public async Task<BaseResultDto> UpdateConsultationPackageCommissionAsyncDto(FinanceConsultationPackageDto dto)
        {
            try
            {
                if (dto == null || dto.ConsultationPackageId <= 0 || dto.CommissionPercent < 0 || dto.CommissionPercent > 100)
                    return new BaseResultDto(isSuccess: false, val: Resource.Notification.InvalidData);

                var affected = await _context.ConsultationPackages
                    .Where(x => x.Id == dto.ConsultationPackageId && !x.Deleted)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(x => x.CommissionPercent, dto.CommissionPercent)
                        .SetProperty(x => x.UpdateDate, (DateTime?)DateTime.Now));

                return affected == 0
                    ? new BaseResultDto(isSuccess: false, val: Resource.Notification.NothingFound)
                    : new BaseResultDto(isSuccess: true);
            }
            catch (Exception ex)
            {
                return new BaseResultDto(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex));
            }
        }


        public async Task<BaseResultDto> UpdatePansionCommissionAsyncDto(FinancePansionDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<FinancePansionDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                    return modelCheker;

                var item = await _context.Pansions.FirstOrDefaultAsync(x => x.Id == dto.PansionId);

                if (item == null)
                    return new BaseResultDto(isSuccess: false, val: Resource.Notification.NothingFound);

                if (dto.CommissionPercent is < 0 or > 100 || dto.DailyCommissionPercent is < 0 or > 100 || dto.HourlyCommissionPercent is < 0 or > 100)
                    return new BaseResultDto(isSuccess: false, val: Resource.Notification.InvalidData);

                if (dto.CommissionPercent.HasValue)
                    item.CommissionPercent = dto.CommissionPercent.Value;
                item.DailyCommissionPercent = dto.DailyCommissionPercent;
                item.HourlyCommissionPercent = dto.HourlyCommissionPercent;

                _context.Pansions.Update(item);
                await _context.SaveChangesAsync();
                return new BaseResultDto(true);
            }
            catch (Exception ex)
            {
                return new BaseResultDto(false, Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex));
            }
        }

    }
}
