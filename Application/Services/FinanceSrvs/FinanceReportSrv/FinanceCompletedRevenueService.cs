using Application.Common.Dto.Result;
using Application.Common.Helpers;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Globalization;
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

    public sealed class CompletedRevenueDayDto
    {
        public string Date { get; set; }
        public double GrossAmount { get; set; }
        public double SiteShareAfterCourierCost { get; set; }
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
            DateTime? to = lastDay.HasValue && lastDay.Value < DateTime.MaxValue.Date ? lastDay.Value.AddDays(1) : null;
            try
            {
                var sources = new List<CompletedRevenueSourceDto>();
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
                foreach (var (source, facts) in ServiceFacts())
                    sources.Add(await AggregateAsync(source, facts, from, to, ct));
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

        public async Task<BaseResultDto<List<CompletedRevenueDayDto>>> GetTrendAsync(int days, CancellationToken ct = default)
        {
            if (days is not (7 or 30 or 90))
                return new(false, "بازهٔ نمودار باید ۷، ۳۰ یا ۹۰ روز باشد.", null);

            try
            {
                var to = VenueBookingDates.TehranNow().Date.AddDays(1);
                var from = to.AddDays(-days);
                var daily = Enumerable.Range(0, days).Select(index => new CompletedRevenueDayDto
                {
                    Date = from.AddDays(index).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                }).ToList();
                var orders = CompletedRevenueQueries.InPeriod(
                    CompletedRevenueQueries.Orders(_context.ProductOrders.AsNoTracking()), from, to);
                await AddTrendFactsAsync(orders, daily, from, ct);

                foreach (var (_, facts) in ServiceFacts())
                    await AddTrendFactsAsync(CompletedRevenueQueries.InPeriod(facts, from, to), daily, from, ct);

                var deliveryPrices = await (
                    from store in _context.ProductOrderStores.AsNoTracking()
                    where !store.Deleted
                    join order in orders on store.ProductOrderId equals order.OrderId
                    group store.DeliveryPrice by order.CompletedAt.Date into day
                    select new { Date = day.Key, Amount = day.Sum() }).ToListAsync(ct);
                var costAdjustments = await (
                    from cost in PastilDeliveryFinance.QueryStoreCosts(_context)
                    join order in orders on cost.OrderId equals order.OrderId
                    group cost.CostAdjustment by order.CompletedAt.Date into day
                    select new { Date = day.Key, Amount = day.Sum() }).ToListAsync(ct);

                foreach (var row in deliveryPrices)
                    daily[(row.Date - from).Days].SiteShareAfterCourierCost -= row.Amount;
                foreach (var row in costAdjustments)
                    daily[(row.Date - from).Days].SiteShareAfterCourierCost -= row.Amount;

                return new(true, daily);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                return new(false, ExceptionResultHelper.ToClientMessage(ex), null);
            }
        }

        private IEnumerable<(string Source, IQueryable<CompletedRevenueFact> Facts)> ServiceFacts()
        {
            var online = ConsultationReservationQuery.Classify(_context.ConsultationPurchases.AsNoTracking());
            yield return ("ClinicReserve", CompletedRevenueQueries.Clinics(_context.ClinicReserves.AsNoTracking()).Concat(
                CompletedRevenueQueries.Consultations(online.Where(row => row.Kind == SettlementKindEnum.Clinic).Select(row => row.Purchase))));
            yield return ("GroomerReserve", CompletedRevenueQueries.Groomers(_context.GroomerReserves.AsNoTracking()));
            yield return ("CoachReserve", CompletedRevenueQueries.Coaches(_context.CoachReserves.AsNoTracking()).Concat(
                CompletedRevenueQueries.Consultations(online.Where(row => row.Kind == SettlementKindEnum.Coach).Select(row => row.Purchase))));
            yield return ("PansionReserve", CompletedRevenueQueries.Pansions(_context.PansionReserves.AsNoTracking()));
            yield return ("SchoolReserve", CompletedRevenueQueries.Schools(_context.SchoolReserves.AsNoTracking()));
            yield return ("ConsultationPurchase", CompletedRevenueQueries.Consultations(online.Where(row => row.Kind == SettlementKindEnum.Consultation).Select(row => row.Purchase)));
            yield return ("Trip", CompletedRevenueQueries.Trips(_context.Trips.AsNoTracking()));
            yield return ("PastilAI", CompletedRevenueQueries.Ai(_context.PastilAiSubscriptions.AsNoTracking()));
        }

        private static async Task AddTrendFactsAsync(IQueryable<CompletedRevenueFact> facts,
            List<CompletedRevenueDayDto> daily, DateTime from, CancellationToken ct)
        {
            var rows = await facts.GroupBy(fact => fact.CompletedAt.Date).Select(day => new
            {
                Date = day.Key,
                GrossAmount = day.Sum(fact => fact.GrossAmount),
                SiteShare = day.Sum(fact => fact.SiteShare),
            }).ToListAsync(ct);

            foreach (var row in rows)
            {
                var target = daily[(row.Date - from).Days];
                target.GrossAmount += row.GrossAmount;
                target.SiteShareAfterCourierCost += row.SiteShare;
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
