using Application.Common.Dto.Result;
using Application.Common.Helpers;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.FinanceReportSrv
{
    public sealed class CompletedRevenueSourceDto
    {
        public string Source { get; set; }
        public long CompletedCount { get; set; }
        public double GrossAmount { get; set; }
        public double SiteShare { get; set; }
        public double DeliveryPrice { get; set; }
        public double DeliveryDiscount { get; set; }
        public double PastilDeliveryDiscount { get; set; }
        public double PastilDeliveryCost { get; set; }
        public double CourierCostAdjustment { get; set; }
        public int PendingPastilDeliveryCostCount { get; set; }
        public double PayableDeliveryPrice => System.Math.Max(0, DeliveryPrice - DeliveryDiscount);
        public double SiteShareAfterCourierCost => SiteShare - CourierCostAdjustment;
    }

    public sealed class CompletedRevenueSummaryDto
    {
        public List<CompletedRevenueSourceDto> Sources { get; set; } = new();
        public long TotalCompletedCount { get; set; }
        public double TotalGrossAmount { get; set; }
        public double TotalSiteShare { get; set; }
        public double TotalDeliveryPrice { get; set; }
        public double TotalPayableDeliveryPrice => Sources.Sum(x => x.PayableDeliveryPrice);
        public double TotalPastilDeliveryDiscount => Sources.Sum(x => x.PastilDeliveryDiscount);
        public double TotalPastilDeliveryCost => Sources.Sum(x => x.PastilDeliveryCost);
        public int PendingPastilDeliveryCostCount => Sources.Sum(x => x.PendingPastilDeliveryCostCount);
        public double TotalSiteShareAfterCourierCost => Sources.Sum(x => x.SiteShareAfterCourierCost);
    }

    public sealed class FinanceCompletedRevenueService
    {
        private readonly IDataBaseContext _context;
        public FinanceCompletedRevenueService(IDataBaseContext context) => _context = context;

        public async Task<BaseResultDto<CompletedRevenueSummaryDto>> GetAsync(FinanceReportInputDto dto, CancellationToken ct = default)
        {
            dto ??= new FinanceReportInputDto();
            var from = dto.FromDate?.Date;
            var lastDay = dto.ToDate?.Date;
            if (from.HasValue && lastDay.HasValue && from.Value > lastDay.Value)
                return new(false, "تاریخ شروع نباید بعد از تاریخ پایان باشد.", null);
            // Inclusive calendar dates; avoid overflow for an unbounded maximum date.
            DateTime? to = lastDay.HasValue && lastDay.Value < DateTime.MaxValue.Date ? lastDay.Value.AddDays(1) : null;
            try
            {
                var sources = new List<CompletedRevenueSourceDto>();
                // Sequential aggregate queries share one DbContext; never load full order/reservation tables.
                var orderFacts = CompletedRevenueQueries.Orders(_context.ProductOrders.AsNoTracking());
                var orderRow = await AggregateAsync("ProductOrder", orderFacts, from, to, ct);
                var orderIds = CompletedRevenueQueries.InPeriod(orderFacts, from, to).Select(x => x.OrderId);
                orderRow.DeliveryPrice = await _context.ProductOrderStores.AsNoTracking()
                    .Where(s => !s.Deleted && orderIds.Contains(s.ProductOrderId))
                    .SumAsync(s => (double?)s.DeliveryPrice, ct) ?? 0;
                orderRow.SiteShare -= orderRow.DeliveryPrice;
                var sponsoredOrders = _context.ProductOrders.AsNoTracking().Where(o => orderIds.Contains(o.Id));
                orderRow.DeliveryDiscount = await sponsoredOrders.SumAsync(o => (double?)(o.PastilDeliveryDiscount + o.ClubDeliveryDiscount), ct) ?? 0;
                orderRow.PastilDeliveryDiscount = await sponsoredOrders.SumAsync(o => (double?)o.PastilDeliveryDiscount, ct) ?? 0;
                var courierCosts = await PastilDeliveryFinance.ReadAsync(_context, orderIds, ct);
                orderRow.PastilDeliveryCost = courierCosts.Cost;
                orderRow.CourierCostAdjustment = courierCosts.CostAdjustment;
                orderRow.PendingPastilDeliveryCostCount = courierCosts.PendingCount;
                sources.Add(orderRow);
                sources.Add(await AggregateAsync("ClinicReserve", CompletedRevenueQueries.Clinics(_context.ClinicReserves.AsNoTracking()), from, to, ct));
                sources.Add(await AggregateAsync("GroomerReserve", CompletedRevenueQueries.Groomers(_context.GroomerReserves.AsNoTracking()), from, to, ct));
                sources.Add(await AggregateAsync("CoachReserve", CompletedRevenueQueries.Coaches(_context.CoachReserves.AsNoTracking()), from, to, ct));
                sources.Add(await AggregateAsync("PansionReserve", CompletedRevenueQueries.Pansions(_context.PansionReserves.AsNoTracking()), from, to, ct));
                sources.Add(await AggregateAsync("SchoolReserve", CompletedRevenueQueries.Schools(_context.SchoolReserves.AsNoTracking()), from, to, ct));
                sources.Add(await AggregateAsync("ConsultationPurchase", CompletedRevenueQueries.Consultations(_context.ConsultationPurchases.AsNoTracking()), from, to, ct));
                sources.Add(await AggregateAsync("Trip", CompletedRevenueQueries.Trips(_context.Trips.AsNoTracking()), from, to, ct));
                sources.Add(await AggregateAsync("PastilAI", CompletedRevenueQueries.Ai(_context.PastilAiSubscriptions.AsNoTracking()), from, to, ct));
                return new(true, new CompletedRevenueSummaryDto { Sources = sources,
                    TotalCompletedCount = sources.Sum(x => x.CompletedCount),
                    TotalGrossAmount = sources.Sum(x => x.GrossAmount), TotalSiteShare = sources.Sum(x => x.SiteShare),
                    TotalDeliveryPrice = sources.Sum(x => x.DeliveryPrice) });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                return new(false, ExceptionResultHelper.ToClientMessage(ex), null);
            }
        }

        private static async Task<CompletedRevenueSourceDto> AggregateAsync(string source, IQueryable<CompletedRevenueFact> query,
            DateTime? from, DateTime? to, CancellationToken ct)
        {
            var row = await CompletedRevenueQueries.InPeriod(query, from, to).GroupBy(x => 1)
                .Select(g => new CompletedRevenueSourceDto { CompletedCount = g.LongCount(),
                    GrossAmount = g.Sum(x => x.GrossAmount), SiteShare = g.Sum(x => x.SiteShare) }).SingleOrDefaultAsync(ct)
                ?? new CompletedRevenueSourceDto();
            row.Source = source;
            return row;
        }
    }
}
