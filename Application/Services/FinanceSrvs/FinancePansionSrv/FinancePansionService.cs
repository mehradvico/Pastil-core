using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Services.FinanceSrvs.FinancePansionSrv.Dto;
using Application.Services.FinanceSrvs.FinancePansionSrv.Iface;
using Application.Services.PansionSrvs.PansionOwnershipSrv;
using Entities.Entities.PansionField;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.FinancePansionSrv
{
    public class FinancePansionService : IFinancePansionService
    {
        private readonly IDataBaseContext _context;

        public FinancePansionService(IDataBaseContext context)
        {
            _context = context;
        }



        public async Task<BaseResultDto<FinancePansionVDto>> SearchPansionAsync(FinancePansionInputDto dto, long? ownerUserId)
        {
            try
            {
                var pansionId = dto?.PansionId ?? 0;
                // ادمین باید پانسیون را مشخص کند؛ مالک بدون شناسه همه‌ی پانسیون‌های خودش را می‌گیرد.
                if (!ownerUserId.HasValue && pansionId <= 0)
                    return new BaseResultDto<FinancePansionVDto>(false, Resource.Notification.InvalidData, null);

                var scope = _context.Pansions.AsNoTracking().AsQueryable();
                if (ownerUserId.HasValue)
                {
                    // خواندن گزارش مال خود به تأیید بودن ارائه‌دهنده وابسته نیست؛ پانسیون حذف‌شده هم گزارش دارد.
                    var owned = PansionOwnershipService.OwnedPansionIds(_context, ownerUserId.Value, approvedOnly: false);
                    scope = scope.Where(p => owned.Contains(p.Id));
                }
                if (pansionId > 0)
                    scope = scope.Where(p => p.Id == pansionId);

                var pansions = await scope.OrderBy(p => p.Id)
                    .Select(p => new FinancePansionInfoVDto
                    {
                        Id = p.Id,
                        Name = p.Name,
                        IsDaycare = p.IsDaycare,
                        Active = p.Active,
                        Deleted = p.Deleted,
                        ProviderId = p.ProviderId,
                        DailyCommissionPercent = p.DailyCommissionPercent,
                        HourlyCommissionPercent = p.HourlyCommissionPercent,
                        HasCommission = p.CommissionPercent > 0 || (p.DailyCommissionPercent > 0 && p.HourlyCommissionPercent > 0)
                    })
                    .ToListAsync();
                if (pansions.Count == 0)
                    return new BaseResultDto<FinancePansionVDto>(false, ownerUserId.HasValue ? Resource.Notification.AccessDenied : Resource.Notification.NothingFound, null);

                var ids = pansions.Select(p => p.Id).ToList();
                var rows = PansionRows(_context.PansionReserves.Where(r => ids.Contains(r.PansionId)), dto?.Permitted);
                await AttachPansionTripsAsync(rows);

                return new BaseResultDto<FinancePansionVDto>(true, new FinancePansionVDto
                {
                    Pansions = pansions,
                    ReserveCount = rows.Count,
                    TotalProviderShare = rows.Sum(x => x.ProviderShare),
                    TotalSiteShare = rows.Sum(x => x.SiteShare),
                    Reservations = rows
                });
            }
            catch
            {
                return new BaseResultDto<FinancePansionVDto>(false, Resource.Notification.Unsuccess, null);
            }
        }

        // ردیف‌های مالی رزرو پانسیون (پرداخت‌شده و لغونشده)؛ PackageName = نام پانسیون.
        private static List<FinanceReservationRowVDto> PansionRows(IQueryable<PansionReserve> source, bool? permitted)
        {
            var query = source.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && r.FinalCommissionApplied
                && r.StatusId == (long)Application.Common.Enumerable.Code.PansionReserveStatusEnum.PansionReserveState_Complete
                && (r.OwnerDecision == (int)Application.Common.Enumerable.Code.PansionReserveOwnerDecisionEnum.NotRequired || r.OwnerDecision == (int)Application.Common.Enumerable.Code.PansionReserveOwnerDecisionEnum.Approved));
            if (permitted.HasValue)
                query = query.Where(r => r.Permitted == permitted.Value);

            return query
                .OrderByDescending(r => r.Id)
                .Select(r => new FinanceReservationRowVDto
                {
                    CompletedAt = r.DoneDate ?? r.CreateDate,
                    ReserveId = r.Id.ToString(),
                    ReserveCode = r.ReserveCode,
                    BookerFullName = (r.Booker != null ? ((r.Booker.FirstName ?? "") + " " + (r.Booker.LastName ?? "")).Trim() : ""),
                    ServiceAmount = r.FinalAmount ?? r.Price,
                    FinalProviderShare = Math.Max(0d, (r.FinalAmount ?? r.Price) - r.RebatePrice - r.SiteShare),
                    PaymentPrice = r.PaymentPrice,
                    CommissionPercent = r.CommissionPercent,
                    ProviderShare = r.ProviderShare,
                    SiteShare = r.SiteShare,
                    StatusLabel = r.Status != null ? r.Status.Name : null,
                    IsPansion = true,
                    PackageName = r.Pansion.Name,
                    Permitted = r.Permitted
                })
                .ToList();
        }

        private async Task AttachPansionTripsAsync(List<FinanceReservationRowVDto> rows)
        {
            var trips = await Application.Services.TripSrv.TripSrv.LinkedPetResanTripHelper.ForPansionReservesAsync(
                _context, rows.Select(r => long.Parse(r.ReserveId)));
            foreach (var row in rows)
            {
                if (!trips.TryGetValue(long.Parse(row.ReserveId), out var trip)) continue;
                row.HasPetResan = true;
                row.PetResanPrice = trip.PaymentPrice > 0 ? trip.PaymentPrice : trip.Price;
            }
        }
    }
}
