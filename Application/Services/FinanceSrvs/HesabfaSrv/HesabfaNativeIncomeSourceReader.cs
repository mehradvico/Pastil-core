using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    public sealed class HesabfaNativeIncomeSource
    {
        public string Key { get; set; }
        public string Title { get; set; }
        public long UserId { get; set; }
        public string PartnerKey { get; set; }
        public DateTime PaidAt { get; set; }
        public decimal Gross { get; set; }
        public decimal Site { get; set; }
        public decimal Partner { get; set; }
        public decimal Delivery { get; set; }
        public decimal DeliveryDiscount { get; set; }
        public decimal DeliveryCostAdjustment { get; set; }
        public bool Completed { get; set; }
        public decimal Debt { get; set; }
        public DateTime? DebtPaidAt { get; set; }
        public decimal Commission { get; set; }
        public bool FinalCommission { get; set; }
        public bool DebtPaidByWallet { get; set; }
        public bool DebtWalletVerified { get; set; }
    }

    // Business fulfillment and wallet tender do not create additional receipts for the same source.
    public sealed class HesabfaNativeIncomeSourceReader
    {
        private readonly IDataBaseContext _db;
        private readonly HesabfaOptions _options;
        public HesabfaNativeIncomeSourceReader(IDataBaseContext db, HesabfaOptions options) { _db = db; _options = options; }
        private IQueryable<string> Tests(string kind) => _db.Payments.AsNoTracking()
            .Where(p => p.CallBackTypeLabel == kind && p.GatewayStatus != null && p.GatewayStatus.StartsWith("TEST_")
                && !_db.Payments.Any(real => real.CallBackTypeLabel == kind && real.CallBackId == p.CallBackId
                    && (real.IsSuccess == true || real.GatewayStatus == "REFUNDED_TO_WALLET"
                        || real.GatewayStatus == "REFUND_PENDING_ADMIN" || real.GatewayStatus == "REFUND_REJECTED_ADMIN")
                    && real.Amount > 0 && (real.GatewayStatus == null || !real.GatewayStatus.StartsWith("TEST_"))))
            .Select(p => p.CallBackId);
        private IQueryable<string> RealPayments(string kind) => _db.Payments.AsNoTracking()
            .Where(p => p.CallBackTypeLabel == kind && (p.IsSuccess == true || p.GatewayStatus == "REFUNDED_TO_WALLET"
                || p.GatewayStatus == "REFUND_PENDING_ADMIN" || p.GatewayStatus == "REFUND_REJECTED_ADMIN") && p.Amount > 0
                && (p.GatewayStatus == null || !p.GatewayStatus.StartsWith("TEST_"))).Select(p => p.CallBackId + "|" + p.UserId);

        public async Task<bool> IsStillPaidAsync(string key, CancellationToken ct)
        {
            var parts = key.Split(':');
            if (parts.Length != 2) throw new HesabfaException("شناسهٔ منبع رسید معتبر نیست.");
            if (parts[0] == "ProductOrder") return await _db.ProductOrders.AsNoTracking()
                .AnyAsync(o => o.Id == parts[1] && o.IsPaid && !o.Deleted && o.ProductOrderStateId != 21, ct);
            if (!long.TryParse(parts[1], out var id)) throw new HesabfaException("شناسهٔ رزرو رسید معتبر نیست.");
            return parts[0] switch
            {
                "ClinicReserve" or "ClinicReserveDebt" => await _db.ClinicReserves.AsNoTracking().AnyAsync(r => r.Id == id && r.IsReserved && !r.IsCancel, ct),
                "CoachReserve" or "CoachReserveDebt" => await _db.CoachReserves.AsNoTracking().AnyAsync(r => r.Id == id && r.IsReserved && !r.IsCancel, ct),
                "GroomerReserve" or "GroomerReserveDebt" => await _db.GroomerReserves.AsNoTracking().AnyAsync(r => r.Id == id && r.IsReserved && !r.IsCancel, ct),
                _ => throw new HesabfaException("نوع منبع رسید درآمد شناخته‌شده نیست.")
            };
        }

        public async Task<List<HesabfaNativeIncomeSource>> ReadAsync(CancellationToken ct)
        {
            _options.ValidateNativeIncome();
            var from = _options.NativeIncomeStartDate.Value;
            var limit = _options.NativeIncomeMaxSources + 1;
            var result = new List<HesabfaNativeIncomeSource>();
            var tests = Tests("ProductOrder");
            var realOrders = RealPayments("ProductOrder");
            var orders = await _db.ProductOrders.AsNoTracking().Where(o => o.IsPaid && !o.Deleted && o.ProductOrderStateId != 21
                && o.PaymentPrice > 0 && !tests.Contains(o.Id)
                && (realOrders.Contains(o.Id + "|" + o.UserId) || _db.Wallets.Any(w => w.ProductOrderId == o.Id && w.UserId == o.UserId
                    && !w.Deleted && !w.Painding && !w.IsIncrease && w.Amount > 0)))
                .Select(o => new { o.Id, o.OrderCode, o.UserId, o.PaymentPrice, o.SiteShare, o.StoreShare, o.PastilDeliveryDiscount,
                    o.ProductOrderStatusId, o.UserReceived,
                    PaidAt = _db.Payments.Where(p => p.CallBackTypeLabel == "ProductOrder" && p.CallBackId == o.Id && p.UserId == o.UserId
                        && (p.IsSuccess == true || p.GatewayStatus == "REFUNDED_TO_WALLET" || p.GatewayStatus == "REFUND_PENDING_ADMIN" || p.GatewayStatus == "REFUND_REJECTED_ADMIN")
                        && (p.GatewayStatus == null || !p.GatewayStatus.StartsWith("TEST_")))
                        .Max(p => (DateTime?)(p.AppliedDate ?? p.CreateDate)) ?? o.CreateDate })
                .Where(o => o.PaidAt >= from).OrderBy(o => o.Id).Take(limit).ToListAsync(ct);
            Check(orders.Count);
            foreach (var order in orders)
            {
                var stores = await _db.ProductOrderStores.AsNoTracking().Where(s => s.ProductOrderId == order.Id && !s.Deleted)
                    .Select(s => new { s.StoreId, s.Store.ProviderId, s.DeliveryPrice, s.DeliveryDiscount,
                        ProviderCost = s.Shipment != null && s.Shipment.Provider == Entities.Entities.ShippingField.ShippingProviderEnum.Miare
                            ? s.Shipment.ProviderCost : null }).ToListAsync(ct);
                var partners = stores.Select(s => s.ProviderId.HasValue ? "provider:" + s.ProviderId.Value : "store:" + s.StoreId).Distinct().ToList();
                var completed = order.ProductOrderStatusId == 18 && order.UserReceived != false;
                if (completed && partners.Count != 1 && order.StoreShare != 0)
                    throw new HesabfaException("سهم تفکیکی ارائه‌دهندگان سفارش مشخص نیست: " + order.Id);
                var delivery = stores.Sum(s => HesabfaLedgerReader.Money(s.DeliveryPrice));
                result.Add(new HesabfaNativeIncomeSource { Key = "ProductOrder:" + order.Id, Title = "سفارش فروشگاه " + order.OrderCode,
                    UserId = order.UserId, PaidAt = order.PaidAt, Gross = HesabfaLedgerReader.Money(order.PaymentPrice),
                    Site = HesabfaLedgerReader.Money(order.SiteShare) - delivery, Partner = HesabfaLedgerReader.Money(order.StoreShare),
                    Delivery = delivery, DeliveryDiscount = HesabfaLedgerReader.Money(order.PastilDeliveryDiscount),
                    DeliveryCostAdjustment = order.PastilDeliveryDiscount > 0 ? stores.Where(s => s.DeliveryDiscount > 0 && s.ProviderCost.HasValue)
                        .Sum(s => HesabfaLedgerReader.Money(s.ProviderCost.Value / 10d) - HesabfaLedgerReader.Money(s.DeliveryPrice)) : 0,
                    PartnerKey = partners.Count == 1 ? partners[0] : null, Completed = completed });
            }
            var clinicTests = Tests("ClinicReserve");
            var realClinics = RealPayments("ClinicReserve");
            var clinics = await _db.ClinicReserves.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && (r.PaymentPrice > 0 || r.DebtPaidDate != null && r.DebtAmount > 0)
                && !clinicTests.Contains(r.Id.ToString()) && ((r.PaidDate ?? r.CreateDate) >= from || r.DebtPaidDate >= from)
                && (realClinics.Contains(r.Id.ToString() + "|" + r.BookerId) || _db.Wallets.Any(w => w.ClinicReserveId == r.Id && w.UserId == r.BookerId
                    && !w.Deleted && !w.Painding && !w.IsIncrease && w.Amount > 0)))
                .OrderBy(r => r.Id).Take(limit).Select(r => new HesabfaNativeIncomeSource { Key = "ClinicReserve:" + r.Id,
                    Title = "رزرو کلینیک " + r.ReserveCode, UserId = r.BookerId, PaidAt = r.PaidDate ?? r.CreateDate,
                    Gross = (decimal)r.PaymentPrice, Site = (decimal)r.SiteShare, Partner = (decimal)r.ProviderShare,
                    PartnerKey = r.Clinic.ProviderId.HasValue ? "provider:" + r.Clinic.ProviderId.Value : "clinic:" + r.ClinicId,
                    Completed = r.Status == 2, Debt = (decimal)r.DebtAmount, DebtPaidAt = r.DebtPaidDate,
                    Commission = r.CommissionPercent, FinalCommission = r.FinalCommissionApplied, DebtPaidByWallet = r.DebtPaidByWallet,
                    DebtWalletVerified = _db.Wallets.Any(w => w.ClinicReserveId == r.Id && w.UserId == r.BookerId
                        && w.Name == "ClinicReserveDebt:" + r.Id && !w.Deleted && !w.Painding && !w.IsIncrease && w.Amount == r.DebtAmount) }).ToListAsync(ct);
            var coachTests = Tests("CoachReserve");
            var realCoaches = RealPayments("CoachReserve");
            var coaches = await _db.CoachReserves.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && (r.PaymentPrice > 0 || r.DebtPaidDate != null && r.DebtAmount > 0)
                && !coachTests.Contains(r.Id.ToString()) && ((r.PaidDate ?? r.CreateDate) >= from || r.DebtPaidDate >= from)
                && (realCoaches.Contains(r.Id.ToString() + "|" + r.BookerId) || _db.Wallets.Any(w => w.CoachReserveId == r.Id && w.UserId == r.BookerId
                    && !w.Deleted && !w.Painding && !w.IsIncrease && w.Amount > 0)))
                .OrderBy(r => r.Id).Take(limit).Select(r => new HesabfaNativeIncomeSource { Key = "CoachReserve:" + r.Id,
                    Title = "رزرو مربی " + r.ReserveCode, UserId = r.BookerId, PaidAt = r.PaidDate ?? r.CreateDate,
                    Gross = (decimal)r.PaymentPrice, Site = (decimal)r.SiteShare, Partner = (decimal)r.ProviderShare,
                    PartnerKey = r.Coach.ProviderId.HasValue ? "provider:" + r.Coach.ProviderId.Value : "coach:" + r.CoachId,
                    Completed = r.Status == 2, Debt = (decimal)r.DebtAmount, DebtPaidAt = r.DebtPaidDate,
                    Commission = r.CommissionPercent, FinalCommission = r.FinalCommissionApplied, DebtPaidByWallet = r.DebtPaidByWallet,
                    DebtWalletVerified = _db.Wallets.Any(w => w.CoachReserveId == r.Id && w.UserId == r.BookerId
                        && w.Name == "CoachReserveDebt:" + r.Id && !w.Deleted && !w.Painding && !w.IsIncrease && w.Amount == r.DebtAmount) }).ToListAsync(ct);
            var groomerTests = Tests("GroomerReserve");
            var realGroomers = RealPayments("GroomerReserve");
            var groomers = await _db.GroomerReserves.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && (r.PaymentPrice > 0 || r.DebtPaidDate != null && r.DebtAmount > 0)
                && !groomerTests.Contains(r.Id.ToString()) && ((r.PaidDate ?? r.CreateDate) >= from || r.DebtPaidDate >= from)
                && (realGroomers.Contains(r.Id.ToString() + "|" + r.BookerId) || _db.Wallets.Any(w => w.GroomerReserveId == r.Id && w.UserId == r.BookerId
                    && !w.Deleted && !w.Painding && !w.IsIncrease && w.Amount > 0)))
                .OrderBy(r => r.Id).Take(limit).Select(r => new HesabfaNativeIncomeSource { Key = "GroomerReserve:" + r.Id,
                    Title = "رزرو آرایشگاه " + r.ReserveCode, UserId = r.BookerId, PaidAt = r.PaidDate ?? r.CreateDate,
                    Gross = (decimal)r.PaymentPrice, Site = (decimal)r.SiteShare, Partner = (decimal)r.ProviderShare,
                    PartnerKey = r.Groomer.ProviderId.HasValue ? "provider:" + r.Groomer.ProviderId.Value : "groomer:" + r.GroomerId,
                    Completed = r.Status == 2, Debt = (decimal)r.DebtAmount, DebtPaidAt = r.DebtPaidDate,
                    Commission = r.CommissionPercent, FinalCommission = r.FinalCommissionApplied, DebtPaidByWallet = r.DebtPaidByWallet,
                    DebtWalletVerified = _db.Wallets.Any(w => w.GroomerReserveId == r.Id && w.UserId == r.BookerId
                        && w.Name == "GroomerReserveDebt:" + r.Id && !w.Deleted && !w.Painding && !w.IsIncrease && w.Amount == r.DebtAmount) }).ToListAsync(ct);
            Check(clinics.Count); Check(coaches.Count); Check(groomers.Count);
            result.AddRange(clinics); result.AddRange(coaches); result.AddRange(groomers);
            var normalized = new List<HesabfaNativeIncomeSource>();
            foreach (var source in result)
            {
                source.Gross = Round(source.Gross); source.Site = Round(source.Site); source.Partner = Round(source.Partner);
                if (!source.Key.StartsWith("ProductOrder:", StringComparison.Ordinal) && source.Completed)
                {
                    if (source.DebtPaidByWallet && source.DebtPaidAt.HasValue && !source.DebtWalletVerified)
                        throw new HesabfaException("سند برداشت قطعی کیف پول برای بدهی رزرو پیدا نشد: " + source.Key);
                    var debt = source.DebtPaidAt.HasValue && source.DebtPaidByWallet && source.DebtWalletVerified ? Round(source.Debt) : 0m;
                    var included = source.Site + source.Partner - source.Gross;
                    if (Math.Abs(included) > .01m && Math.Abs(included - debt) > .01m)
                        throw new HesabfaException("سهم بدهی پرداخت‌شده با رزرو سازگار نیست: " + source.Key);
                    var debtSite = included > .01m && !source.FinalCommission ? Round(source.Debt * source.Commission / 100m) : 0m;
                    source.Site -= debtSite; source.Partner -= included - debtSite;
                    if (debt > 0 && source.DebtPaidAt.Value >= from)
                    {
                        var parts = source.Key.Split(':');
                        normalized.Add(new HesabfaNativeIncomeSource { Key = parts[0] + "Debt:" + parts[1],
                            Title = "پرداخت بدهی " + source.Title, UserId = source.UserId, PartnerKey = source.PartnerKey,
                            PaidAt = source.DebtPaidAt.Value, Gross = debt, Site = debtSite, Partner = debt - debtSite, Completed = true });
                    }
                }
                if (source.Completed && Math.Abs(source.Gross - source.Site - source.Partner - source.Delivery) > .01m)
                    throw new HesabfaException("جمع سهم‌های منبع تکمیل‌شده با پرداخت واقعی برابر نیست: " + source.Key);
                if (source.PaidAt >= from && source.Gross > 0) normalized.Add(source);
            }
            Check(normalized.Count);
            return normalized;
        }
        private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
        private void Check(int count)
        {
            if (count > _options.NativeIncomeMaxSources) throw new HesabfaException("تعداد منابع رسید درآمد از سقف امن بیشتر است؛ پردازش ناقص انجام نمی‌شود.");
        }
    }
}
