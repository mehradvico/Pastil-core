using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Helpers;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Application.Services.FinanceSrvs.FinanceReportSrv.FinanceReportRules;

namespace Application.Services.FinanceSrvs.FinanceReportSrv
{
    public class FinanceReportInputDto
    {
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
    }

    public interface IFinanceReportService
    {
        Task<BaseResultDto<Summary>> GetAsync(FinanceReportInputDto dto);
    }

    // گزارش مالی یکپارچه: همه‌ی پولی که کاربر پرداخت کرده (درگاه + کیف پول) به تفکیک منبع، همراه سهم سایت و شریک.
    // منبع حقیقت: جدول Payments (درگاه‌های موفق) و دفتر Wallets (برداشت‌ها و اعتبارها).
    public class FinanceReportService : IFinanceReportService
    {
        private readonly IDataBaseContext _context;

        public FinanceReportService(IDataBaseContext context)
        {
            _context = context;
        }

        public async Task<BaseResultDto<Summary>> GetAsync(FinanceReportInputDto dto)
        {
            try
            {
                dto ??= new FinanceReportInputDto();
                var from = dto.FromDate?.Date;
                var to = dto.ToDate?.Date.AddDays(1);

                var payments = _context.Payments.AsNoTracking().Where(p => p.IsSuccess == true);
                var wallets = _context.Wallets.AsNoTracking().Where(w => !w.Deleted && !w.Painding);
                if (from.HasValue) { payments = payments.Where(p => p.CreateDate >= from.Value); wallets = wallets.Where(w => w.CreateDate >= from.Value); }
                if (to.HasValue) { payments = payments.Where(p => p.CreateDate < to.Value); wallets = wallets.Where(w => w.CreateDate < to.Value); }

                // درگاه: به تفکیک منبع
                var gateway = (await payments
                    .GroupBy(p => p.CallBackTypeLabel)
                    .Select(g => new { Label = g.Key, Count = g.Count(), Amount = g.Sum(x => x.Amount) })
                    .ToListAsync())
                    .GroupBy(x => NormalizeSource(x.Label))
                    .ToDictionary(g => g.Key ?? "", g => new { Count = g.Sum(x => x.Count), Amount = g.Sum(x => x.Amount) });

                var debits = wallets.Where(w => !w.IsIncrease);
                var walletSpent = new Dictionary<string, double>
                {
                    ["ProductOrder"] = await debits.Where(w => w.ProductOrderId != null).SumAsync(w => (double?)w.Amount) ?? 0,
                    ["PansionReserve"] = await debits.Where(w => w.PansionReserveId != null).SumAsync(w => (double?)w.Amount) ?? 0,
                    ["SchoolReserve"] = await debits.Where(w => w.SchoolReserveId != null).SumAsync(w => (double?)w.Amount) ?? 0,
                    ["GroomerReserve"] = await debits.Where(w => w.GroomerReserveId != null).SumAsync(w => (double?)w.Amount) ?? 0,
                    ["ClinicReserve"] = await debits.Where(w => w.ClinicReserveId != null).SumAsync(w => (double?)w.Amount) ?? 0,
                    ["CoachReserve"] = await debits.Where(w => w.CoachReserveId != null).SumAsync(w => (double?)w.Amount) ?? 0,
                    ["ConsultationPurchase"] = await debits.Where(w => w.ConsultationPurchaseId != null).SumAsync(w => (double?)w.Amount) ?? 0,
                    ["Trip"] = await debits.Where(w => w.TripId != null).SumAsync(w => (double?)w.Amount) ?? 0,
                    ["Cargo"] = await debits.Where(w => w.CargoId != null).SumAsync(w => (double?)w.Amount) ?? 0,
                    ["PastilAI"] = await debits.Where(w => w.PastilAiSubscriptionId != null).SumAsync(w => (double?)w.Amount) ?? 0,
                };

                // Transfer installments have their own payment label and wallet debits without a reserve FK.
                // Attribute the installments retained by a no-show to the same source as the retained share.
                var noShowTransferPayments = from transfer in _context.Set<ReservationTransferSettlement>().AsNoTracking()
                                             join noShow in _context.Set<ReservationNoShow>().AsNoTracking()
                                                 on new { transfer.Kind, transfer.ReserveId } equals new { noShow.Kind, noShow.ReserveId }
                                             where transfer.PaymentId.HasValue
                                             select new { transfer.Kind, transfer.PaymentId };
                var transferGateway = await (from transfer in noShowTransferPayments
                                             join payment in payments on transfer.PaymentId.Value equals payment.Id
                                             group payment by transfer.Kind into g
                                             select new { Kind = g.Key, Count = g.Count(), Amount = g.Sum(p => p.Amount) }).ToListAsync();
                foreach (var row in transferGateway)
                {
                    var source = char.ToUpperInvariant(row.Kind[0]) + row.Kind[1..] + "Reserve";
                    gateway.TryGetValue(source, out var original);
                    gateway[source] = new { Count = (original?.Count ?? 0) + row.Count, Amount = (original?.Amount ?? 0) + row.Amount };
                }
                var transferWallet = await (from transfer in noShowTransferPayments
                                            join debit in debits on transfer.PaymentId equals debit.PaymentId
                                            group debit by transfer.Kind into g
                                            select new { Kind = g.Key, Amount = g.Sum(w => w.Amount) }).ToListAsync();
                foreach (var row in transferWallet)
                {
                    var source = char.ToUpperInvariant(row.Kind[0]) + row.Kind[1..] + "Reserve";
                    walletSpent[source] += row.Amount;
                }

                // سهم سایت هر منبع (از ستون‌های SiteShare ثبت‌شده‌ی رکوردهای معتبر)

                var orders = _context.ProductOrders.AsNoTracking().Where(o => !o.Deleted && o.IsPaid &&
                    o.ProductOrderStateId != (long)ProductOrderStateEnum.ProductOrderState_Canceled);

                var pansions = _context.PansionReserves.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && r.StatusId == (long)Common.Enumerable.Code.PansionReserveStatusEnum.PansionReserveState_Complete);
                var schools = _context.SchoolReserves.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && r.StatusId == (long)Common.Enumerable.Code.SchoolReserveStatusEnum.Complete);
                var groomers = _context.GroomerReserves.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && r.Status == (int)Application.Services.GroomerSrvs.GroomerReserveSrv.GroomerReserveStatusEnum.Complete);
                var clinics = _context.ClinicReserves.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && r.Status == (int)Application.Services.ClinicSrvs.ClinicReserveSrv.ClinicReserveStatusEnum.Complete);
                var coaches = _context.CoachReserves.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && r.Status == (int)Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveStatusEnum.Complete);
                var paidStatuses = new[] { (int)ConsultationPurchaseStatusEnum.Paid, (int)ConsultationPurchaseStatusEnum.Active, (int)ConsultationPurchaseStatusEnum.Completed };
                var consultations = _context.ConsultationPurchases.AsNoTracking().Where(c => paidStatuses.Contains(c.Status));
                var trips = _context.Trips.AsNoTracking().Where(t => t.IsPaid);
                if (from.HasValue)
                {
                    orders = orders.Where(x => x.CreateDate >= from.Value);
                    pansions = pansions.Where(x => x.CreateDate >= from.Value); schools = schools.Where(x => x.CreateDate >= from.Value);
                    consultations = consultations.Where(x => x.CreateDate >= from.Value); trips = trips.Where(x => x.CreateDate >= from.Value);
                    groomers = groomers.Where(x => x.CreateDate >= from.Value);
                    clinics = clinics.Where(x => x.CreateDate >= from.Value);
                    coaches = coaches.Where(x => x.CreateDate >= from.Value);
                }
                if (to.HasValue)
                {
                    orders = orders.Where(x => x.CreateDate < to.Value);
                    pansions = pansions.Where(x => x.CreateDate < to.Value); schools = schools.Where(x => x.CreateDate < to.Value);
                    consultations = consultations.Where(x => x.CreateDate < to.Value); trips = trips.Where(x => x.CreateDate < to.Value);
                    groomers = groomers.Where(x => x.CreateDate < to.Value);
                    clinics = clinics.Where(x => x.CreateDate < to.Value);
                    coaches = coaches.Where(x => x.CreateDate < to.Value);
                }

                var financialOrderIds = orders.Select(o => o.Id);
                var orderDelivery = await _context.ProductOrderStores.AsNoTracking()
                    .Where(s => !s.Deleted && financialOrderIds.Contains(s.ProductOrderId))
                    .SumAsync(s => (double?)s.DeliveryPrice) ?? 0;
                // DeliveryPrice remains the full courier obligation; subsidies reduce only Pastil's share.
                var siteShare = new Dictionary<string, double>
                {
                    ["ProductOrder"] = (await orders.SumAsync(x => (double?)x.SiteShare) ?? 0) - orderDelivery,
                    ["PansionReserve"] = await pansions.SumAsync(x => (double?)x.SiteShare) ?? 0,
                    ["SchoolReserve"] = await schools.SumAsync(x => (double?)x.SiteShare) ?? 0,
                    ["GroomerReserve"] = await groomers.SumAsync(x => (double?)x.SiteShare) ?? 0,
                    ["ClinicReserve"] = await clinics.SumAsync(x => (double?)x.SiteShare) ?? 0,
                    ["CoachReserve"] = await coaches.SumAsync(x => (double?)x.SiteShare) ?? 0,
                    ["ConsultationPurchase"] = await consultations.SumAsync(x => (double?)x.SiteShare) ?? 0,
                    ["Trip"] = await trips.SumAsync(x => (double?)x.SiteShare) ?? 0,
                };
                var noShows = _context.Set<ReservationNoShow>().AsNoTracking();
                if (from.HasValue) noShows = noShows.Where(r => r.ReserveCreatedAt >= from.Value);
                if (to.HasValue) noShows = noShows.Where(r => r.ReserveCreatedAt < to.Value);
                var retained = await noShows.GroupBy(r => r.Kind)
                    .Select(g => new { Kind = g.Key, Amount = g.Sum(r => r.RetainedAmount) }).ToListAsync();
                foreach (var row in retained)
                {
                    var source = char.ToUpperInvariant(row.Kind[0]) + row.Kind[1..] + "Reserve";
                    siteShare[source] += row.Amount;
                }

                var rows = new List<SourceRow>();
                var deliveryDiscount = await orders.SumAsync(x => (double?)(x.ClubDeliveryDiscount + x.PastilDeliveryDiscount)) ?? 0;
                var pastilDeliveryDiscount = await orders.SumAsync(x => (double?)x.PastilDeliveryDiscount) ?? 0;
                var courierCosts = await PastilDeliveryFinance.ReadAsync(_context, financialOrderIds);
                foreach (var key in SourceKeys)
                {
                    gateway.TryGetValue(key, out var g);
                    var gatewayPaid = g?.Amount ?? 0;
                    var spent = walletSpent[key];
                    var received = Received(gatewayPaid, spent);
                    // بیمه، بار و اشتراک هوش مصنوعی مستقیم درآمد سایت‌اند
                    var site = siteShare.TryGetValue(key, out var s) ? s : received;
                    rows.Add(new SourceRow
                    {
                        Source = key,
                        PaymentCount = g?.Count ?? 0,
                        GatewayPaid = gatewayPaid,
                        WalletSpent = spent,
                        Received = received,
                        SiteShare = site,
                        DeliveryPrice = key == "ProductOrder" ? orderDelivery : 0,
                        DeliveryDiscount = key == "ProductOrder" ? deliveryDiscount : 0,
                        PastilDeliveryDiscount = key == "ProductOrder" ? pastilDeliveryDiscount : 0,
                        PastilDeliveryCost = key == "ProductOrder" ? courierCosts.Cost : 0,
                        CourierCostAdjustment = key == "ProductOrder" ? courierCosts.CostAdjustment : 0,
                        PendingPastilDeliveryCostCount = key == "ProductOrder" ? courierCosts.PendingCount : 0,
                        PartnerShare = new[] { "ClinicReserve", "CoachReserve", "GroomerReserve", "PansionReserve", "SchoolReserve" }.Contains(key)
                            ? ProviderReserveSettlement(received, site) : PartnerShare(received - (key == "ProductOrder" ? orderDelivery : 0), site)
                    });
                }

                // اعتبارهای کیف پول بدون پرداخت درگاهی = بازپرداخت/تعدیل؛ شارژ درگاهی جدا
                var refunded = await wallets.Where(w => w.IsIncrease && w.PaymentId == null).SumAsync(w => (double?)w.Amount) ?? 0;
                var topUps = gateway.TryGetValue(PaymentCallbackTypeEnum.Wallet.ToString(), out var t) ? t.Amount : 0;

                var cancelledCourierCost = await PastilDeliveryFinance.CancelledCostAsync(_context, from, to);
                return new BaseResultDto<Summary>(true, Build(rows, refunded, topUps, cancelledCourierCost));
            }
            catch (Exception ex)
            {
                return new BaseResultDto<Summary>(false, ExceptionResultHelper.ToClientMessage(ex), null);
            }
        }
    }
}
