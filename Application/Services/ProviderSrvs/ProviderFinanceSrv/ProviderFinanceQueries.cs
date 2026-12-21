using Application.Services.FinanceSrvs.SettlementSrv;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using Entities.Entities;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.ProviderSrvs.ProviderFinanceSrv
{
    public sealed class GroupRow
    {
        public long Key { get; set; }
        public SettlementKindEnum ActivityKind { get; set; }
        public int Count { get; set; }
        public int UnsettledCount { get; set; }
        public double ServiceAmount { get; set; }
        public double FinalProviderShare { get; set; }
        public double ProviderShare { get; set; }
        public double SiteShare { get; set; }
        public double SettledShare { get; set; }
        public double UnsettledShare { get; set; }
    }

    public sealed class StoreOrderRow
    {
        public double DeliveryPrice { get; set; }
        public long StoreId { get; set; }
        public string OrderId { get; set; }
        public double StoreShare { get; set; }
        public double SiteShare { get; set; }
        public bool Permitted { get; set; }
        public bool? UserReceived { get; set; }
    }

    public sealed class OrderSpan
    {
        public string OrderId { get; set; }
        public int StoreCount { get; set; }
        public int ProviderCount { get; set; }
    }

    public sealed class SettlementStatRow
    {
        public long ProviderId { get; set; }
        public SettlementKindEnum Kind { get; set; }
        public double Paid { get; set; }
        public int Count { get; set; }
        public DateTime? Last { get; set; }
    }

    /// <summary>
    /// کوئری‌های تجمیعی حسابداری ارائه‌دهنده. جدا شده‌اند تا ترجمه‌ی آن‌ها به SQL بدون دیتابیس تست شود (ToQueryString).
    /// منبع «چه ردیف‌هایی قابل تسویه‌اند» همیشه SettlementSources است.
    /// </summary>
    public static class ProviderFinanceQueries
    {



        public static IQueryable<GroupRow> GroomerReserveGroups(IDataBaseContext context, IReadOnlyCollection<long> groomerIds)
            => SettlementSources.GroomerReserves(context, groomerIds)
                .GroupBy(r => r.GroomerId)
                .Select(g => new GroupRow
                {
                    Key = g.Key,
                    Count = g.Count(),
                    UnsettledCount = g.Count(x => !x.Permitted),
                    ServiceAmount = g.Sum(x => (x.FinalAmount ?? x.Price)),
                    FinalProviderShare = g.Sum(x => ((x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare > 0d ? (x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare : 0d)),
                    ProviderShare = g.Sum(x => x.ProviderShare),
                    SiteShare = g.Sum(x => x.SiteShare),
                    SettledShare = g.Sum(x => x.Permitted ? x.ProviderShare : 0d),
                    UnsettledShare = g.Sum(x => x.Permitted ? 0d : x.ProviderShare),
                });

        public static IQueryable<GroupRow> ClinicReserveGroups(IDataBaseContext context, IReadOnlyCollection<long> clinicIds)
            => SettlementSources.ClinicReserves(context, clinicIds)
                .GroupBy(r => r.ClinicId)
                .Select(g => new GroupRow
                {
                    Key = g.Key,
                    Count = g.Count(),
                    UnsettledCount = g.Count(x => !x.Permitted),
                    ServiceAmount = g.Sum(x => (x.FinalAmount ?? x.Price)),
                    FinalProviderShare = g.Sum(x => ((x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare > 0d ? (x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare : 0d)),
                    ProviderShare = g.Sum(x => x.ProviderShare),
                    SiteShare = g.Sum(x => x.SiteShare),
                    SettledShare = g.Sum(x => x.Permitted ? x.ProviderShare : 0d),
                    UnsettledShare = g.Sum(x => x.Permitted ? 0d : x.ProviderShare),
                });
        public static IQueryable<GroupRow> CoachReserveGroups(IDataBaseContext context, IReadOnlyCollection<long> coachIds)
            => SettlementSources.CoachReserves(context, coachIds)
                .GroupBy(r => r.CoachId)
                .Select(g => new GroupRow
                {
                    Key = g.Key,
                    Count = g.Count(),
                    UnsettledCount = g.Count(x => !x.Permitted),
                    ServiceAmount = g.Sum(x => (x.FinalAmount ?? x.Price)),
                    FinalProviderShare = g.Sum(x => ((x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare > 0d ? (x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare : 0d)),
                    ProviderShare = g.Sum(x => x.ProviderShare),
                    SiteShare = g.Sum(x => x.SiteShare),
                    SettledShare = g.Sum(x => x.Permitted ? x.ProviderShare : 0d),
                    UnsettledShare = g.Sum(x => x.Permitted ? 0d : x.ProviderShare),
                });



        public static IQueryable<GroupRow> ProviderConsultationGroups(IDataBaseContext context, IReadOnlyCollection<long> providerIds)
        {
            var settled = context.SettlementReservations.Where(link => link.ConsultationPurchaseId != null)
                .Select(link => new { PurchaseId = link.ConsultationPurchaseId }).Distinct();
            var purchases = from row in ConsultationReservationQuery.Classify(SettlementSources.ProviderConsultationPurchases(context, providerIds))
                            join link in settled on (long?)row.Purchase.Id equals link.PurchaseId into links
                            from link in links.DefaultIfEmpty()
                            select new {
                                row.Purchase.ProviderId, row.Kind, row.Purchase.ProviderShare, row.Purchase.SiteShare,
                                Permitted = row.Purchase.Permitted || link.PurchaseId != null,
                            };
            return purchases.GroupBy(purchase => new { ProviderId = purchase.ProviderId.Value, purchase.Kind }).Select(group => new GroupRow {
                Key = group.Key.ProviderId, ActivityKind = group.Key.Kind,
                Count = group.Count(), UnsettledCount = group.Count(purchase => !purchase.Permitted),
                ServiceAmount = group.Sum(purchase => purchase.ProviderShare + purchase.SiteShare),
                FinalProviderShare = group.Sum(purchase => purchase.ProviderShare),
                ProviderShare = group.Sum(purchase => purchase.ProviderShare), SiteShare = group.Sum(purchase => purchase.SiteShare),
                SettledShare = group.Sum(purchase => purchase.Permitted ? purchase.ProviderShare : 0d),
                UnsettledShare = group.Sum(purchase => purchase.Permitted ? 0d : purchase.ProviderShare),
            });
        }

        public static IQueryable<GroupRow> ClinicConsultationGroups(IDataBaseContext context, IReadOnlyCollection<long> clinicIds)
            => SettlementSources.ClinicConsultationPurchases(context, clinicIds)
                .GroupBy(p => p.ClinicId.Value)
                .Select(g => new GroupRow
                {
                    Key = g.Key,
                    Count = g.Count(),
                    UnsettledCount = g.Count(x => !x.Permitted),
                    ServiceAmount = g.Sum(x => x.ProviderShare + x.SiteShare),
                    FinalProviderShare = g.Sum(x => x.ProviderShare),
                    ProviderShare = g.Sum(x => x.ProviderShare),
                    SiteShare = g.Sum(x => x.SiteShare),
                    SettledShare = g.Sum(x => x.Permitted ? x.ProviderShare : 0d),
                    UnsettledShare = g.Sum(x => x.Permitted ? 0d : x.ProviderShare),
                });

        public static IQueryable<GroupRow> CoachConsultationGroups(IDataBaseContext context, IReadOnlyCollection<long> coachIds)
            => SettlementSources.CoachConsultationPurchases(context, coachIds)
                .GroupBy(p => p.CoachId.Value)
                .Select(g => new GroupRow
                {
                    Key = g.Key,
                    Count = g.Count(),
                    UnsettledCount = g.Count(x => !x.Permitted),
                    ServiceAmount = g.Sum(x => x.ProviderShare + x.SiteShare),
                    FinalProviderShare = g.Sum(x => x.ProviderShare),
                    ProviderShare = g.Sum(x => x.ProviderShare),
                    SiteShare = g.Sum(x => x.SiteShare),
                    SettledShare = g.Sum(x => x.Permitted ? x.ProviderShare : 0d),
                    UnsettledShare = g.Sum(x => x.Permitted ? 0d : x.ProviderShare),
                });



        /// <summary>ثبت‌نام مدرسه‌های یک ارائه‌دهنده به‌ازای هر مدرسه؛ Key = SchoolId (ردیف‌های استخر «مدرسه»).</summary>
        public static IQueryable<GroupRow> SchoolReserveGroupsBySchool(IDataBaseContext context, long providerId)
            => SettlementSources.ProviderSchoolReserves(context, providerId)
                .GroupBy(r => r.SchoolCourse.SchoolId)
                .Select(g => new GroupRow
                {
                    Key = g.Key,
                    Count = g.Count(),
                    UnsettledCount = g.Count(x => !x.Permitted),
                    ServiceAmount = g.Sum(x => (x.FinalAmount ?? x.Price)),
                    FinalProviderShare = g.Sum(x => ((x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare > 0d ? (x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare : 0d)),
                    ProviderShare = g.Sum(x => x.ProviderShare),
                    SiteShare = g.Sum(x => x.SiteShare),
                    SettledShare = g.Sum(x => x.Permitted ? x.ProviderShare : 0d),
                    UnsettledShare = g.Sum(x => x.Permitted ? 0d : x.ProviderShare),
                });

        /// <summary>ثبت‌نام همه‌ی مدرسه‌های ارائه‌دهنده؛ Key = ProviderId (استخر «مدرسه»).</summary>
        public static IQueryable<GroupRow> ProviderSchoolReserveGroups(IDataBaseContext context, IReadOnlyCollection<long> providerIds)
            => SettlementSources.ProviderSchoolReserves(context, providerIds)
                .GroupBy(r => r.SchoolCourse.School.ProviderId.Value)
                .Select(g => new GroupRow
                {
                    Key = g.Key,
                    Count = g.Count(),
                    UnsettledCount = g.Count(x => !x.Permitted),
                    ServiceAmount = g.Sum(x => (x.FinalAmount ?? x.Price)),
                    FinalProviderShare = g.Sum(x => ((x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare > 0d ? (x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare : 0d)),
                    ProviderShare = g.Sum(x => x.ProviderShare),
                    SiteShare = g.Sum(x => x.SiteShare),
                    SettledShare = g.Sum(x => x.Permitted ? x.ProviderShare : 0d),
                    UnsettledShare = g.Sum(x => x.Permitted ? 0d : x.ProviderShare),
                });

        /// <summary>رزرو پانسیون‌های یک ارائه‌دهنده به‌ازای هر پانسیون؛ Key = PansionId (ردیف‌های استخر «پانسیون»).</summary>
        public static IQueryable<GroupRow> PansionReserveGroupsByPansion(IDataBaseContext context, long providerId)
            => SettlementSources.ProviderPansionReserves(context, providerId)
                .GroupBy(r => r.PansionId)
                .Select(g => new GroupRow
                {
                    Key = g.Key,
                    Count = g.Count(),
                    UnsettledCount = g.Count(x => !x.Permitted),
                    ServiceAmount = g.Sum(x => (x.FinalAmount ?? x.Price)),
                    FinalProviderShare = g.Sum(x => ((x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare > 0d ? (x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare : 0d)),
                    ProviderShare = g.Sum(x => x.ProviderShare),
                    SiteShare = g.Sum(x => x.SiteShare),
                    SettledShare = g.Sum(x => x.Permitted ? x.ProviderShare : 0d),
                    UnsettledShare = g.Sum(x => x.Permitted ? 0d : x.ProviderShare),
                });

        /// <summary>رزرو همه‌ی پانسیون‌های ارائه‌دهنده؛ Key = ProviderId (استخر «پانسیون»).</summary>
        public static IQueryable<GroupRow> ProviderPansionReserveGroups(IDataBaseContext context, IReadOnlyCollection<long> providerIds)
            => SettlementSources.ProviderPansionReserves(context, providerIds)
                .GroupBy(r => r.Pansion.ProviderId.Value)
                .Select(g => new GroupRow
                {
                    Key = g.Key,
                    Count = g.Count(),
                    UnsettledCount = g.Count(x => !x.Permitted),
                    ServiceAmount = g.Sum(x => (x.FinalAmount ?? x.Price)),
                    FinalProviderShare = g.Sum(x => ((x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare > 0d ? (x.FinalAmount ?? x.Price) - x.RebatePrice - x.SiteShare : 0d)),
                    ProviderShare = g.Sum(x => x.ProviderShare),
                    SiteShare = g.Sum(x => x.SiteShare),
                    SettledShare = g.Sum(x => x.Permitted ? x.ProviderShare : 0d),
                    UnsettledShare = g.Sum(x => x.Permitted ? 0d : x.ProviderShare),
                });

        /// <summary>هر (فروشگاه، سفارش) یک‌بار؛ سهم در سطح خودِ سفارش ذخیره شده است.</summary>
        public static IQueryable<StoreOrderRow> StoreOrderRows(IDataBaseContext context, IReadOnlyCollection<long> storeIds)
        {
            var eligibleOrderIds = SettlementSources.StoreOrders(context, storeIds).Select(o => o.Id);
            return context.ProductOrderStores
                .Where(pos => !pos.Deleted && storeIds.Contains(pos.StoreId)
                    && eligibleOrderIds.Contains(pos.ProductOrderId))
                .Select(pos => new StoreOrderRow
                {
                    StoreId = pos.StoreId,
                    OrderId = pos.ProductOrderId,
                    StoreShare = pos.ProductOrder.StoreShare,
                    SiteShare = pos.ProductOrder.SiteShare - pos.ProductOrder.ProductOrderStores.Where(s => !s.Deleted).Sum(s => s.DeliveryPrice),
                    DeliveryPrice = pos.ProductOrder.ProductOrderStores.Where(s => !s.Deleted).Sum(s => s.DeliveryPrice),
                    Permitted = pos.ProductOrder.Permitted || context.SettlementStores.Any(l => l.ProductOrderId == pos.ProductOrderId),
                    UserReceived = pos.ProductOrder.UserReceived,
                })
                .Distinct();
        }

        /// <summary>هر سفارش چند فروشگاه و چند ارائه‌دهنده‌ی متفاوت دارد (فروشگاه بدون ارائه‌دهنده = -1، یک ارائه‌دهنده‌ی جدا).</summary>
        public static IQueryable<OrderSpan> OrderSpans(IDataBaseContext context, IReadOnlyCollection<string> orderIds)
            => context.ProductOrderStores
                .Where(pos => !pos.Deleted && orderIds.Contains(pos.ProductOrderId))
                .GroupBy(pos => pos.ProductOrderId)
                .Select(g => new OrderSpan
                {
                    OrderId = g.Key,
                    StoreCount = g.Select(x => x.StoreId).Distinct().Count(),
                    ProviderCount = g.Select(x => x.Store.ProviderId ?? -1).Distinct().Count(),
                });

        public static IQueryable<SettlementStatRow> SettlementStats(IDataBaseContext context, IReadOnlyCollection<long> providerIds)
            => context.Settlements
                .Where(s => s.ProviderId != null && providerIds.Contains(s.ProviderId.Value))
                .GroupBy(s => new { ProviderId = s.ProviderId.Value, s.Kind })
                .Select(g => new SettlementStatRow
                {
                    ProviderId = g.Key.ProviderId,
                    Kind = g.Key.Kind,
                    Paid = g.Sum(x => x.PaidPrice),
                    Count = g.Count(),
                    Last = g.Max(x => (DateTime?)x.CreateDate),
                });
    }
}
