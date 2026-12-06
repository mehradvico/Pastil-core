using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    // Read-only projections. A payment, a wallet debit and an order are not three sales.
    // The customer current account holds both purchase advances and cash wallet balances.
    public sealed class HesabfaLedgerReader
    {
        private readonly IDataBaseContext _db;
        private readonly HesabfaOptions _options;
        private HashSet<string> _nativeIncomeSources = new(StringComparer.Ordinal);
        private DateTime? _nativeScopeFrom;
        private DateTime? _nativeScopeTo;
        public void SetNativeIncomeSources(IEnumerable<string> keys) => _nativeIncomeSources = new HashSet<string>(keys, StringComparer.Ordinal);
        public void SetNativeIncomeScope(DateTime? from, DateTime? to) { _nativeScopeFrom = from; _nativeScopeTo = to; }
        private bool InNativeScope(DateTime? paidAt) => paidAt.HasValue && _nativeScopeFrom.HasValue
            && _nativeScopeTo.HasValue && paidAt.Value >= _nativeScopeFrom.Value && paidAt.Value.Date <= _nativeScopeTo.Value.Date;
        public HesabfaLedgerReader(IDataBaseContext db, HesabfaOptions options) { _db = db; _options = options; }

        private sealed class Sale
        {
            public long Id { get; set; }
            public DateTime Date { get; set; }
            public long UserId { get; set; }
            public long? ProviderId { get; set; }
            public long VenueId { get; set; }
            public double Site { get; set; }
            public double Partner { get; set; }
            public double Paid { get; set; }
            public DateTime? DebtPaidAt { get; set; }
            public double Debt { get; set; }
            public decimal Commission { get; set; }
            public bool FinalCommission { get; set; }
            public DateTime PaidAt { get; set; }
            public bool DebtPaidByWallet { get; set; }
        }

        public Task<HesabfaDayPreviewDto> ReadDayAsync(DateTime date, CancellationToken ct) =>
            ReadPeriodAsync(date.Date, date.Date.AddDays(1), ct);

        public async Task<bool> HasActivityAsync(DateTime from, DateTime toExclusive, CancellationToken ct)
        {
            if (from >= toExclusive) return false;
            try { return (await ReadPeriodAsync(from.Date, toExclusive.Date, ct)).SourceCount > 0; }
            // A full period exceeding the journal limit necessarily contains activity.
            catch (HesabfaLedgerLimitException) { return true; }
        }

        public async Task<HesabfaDayPreviewDto> ReadOpeningAsync(DateTime firstDay, CancellationToken ct)
        {
            var opening = new HesabfaDayPreviewDto { Date = firstDay.Date };
            var balances = new Dictionary<(string Account, string Contact), decimal>();
            await AccumulateAsync(new DateTime(1753, 1, 1), firstDay.Date);
            opening.Lines = balances.Where(x => x.Value != 0).Select(x => new HesabfaLedgerLine
                { Account = x.Key.Account, ContactKey = x.Key.Contact, SignedAmount = x.Value, Source = "OpeningBalance" }).ToList();
            if (opening.Lines.Count > _options.MaxRowsPerDay) throw new HesabfaLedgerLimitException();
            return opening;

            async Task AccumulateAsync(DateTime from, DateTime to)
            {
                ct.ThrowIfCancellationRequested();
                HesabfaDayPreviewDto chunk;
                try { chunk = await ReadPeriodAsync(from, to, ct); }
                catch (HesabfaLedgerLimitException) when ((to - from).TotalDays > 1)
                {
                    var middle = from.AddDays(Math.Floor((to - from).TotalDays / 2));
                    await AccumulateAsync(from, middle);
                    await AccumulateAsync(middle, to);
                    return;
                }
                opening.SourceCount += chunk.SourceCount;
                foreach (var line in chunk.Lines)
                {
                    // Prior-period income is equity, never revenue of the new year.
                    var account = line.Account == _options.RevenueAccount ? _options.OpeningEquityAccount : line.Account;
                    var key = (account, line.ContactKey);
                    balances[key] = balances.TryGetValue(key, out var amount) ? amount + line.SignedAmount : line.SignedAmount;
                }
            }
        }

        private async Task<HesabfaDayPreviewDto> ReadPeriodAsync(DateTime day, DateTime to, CancellationToken ct)
        {
            _options.Validate();
            var result = new HesabfaDayPreviewDto { Date = day };
            var testClinics = TestIds("ClinicReserve");
            var testGroomers = TestIds("GroomerReserve");
            var testCoaches = TestIds("CoachReserve");
            var testPansions = TestIds("PansionReserve");
            var testSchools = TestIds("SchoolReserve");
            var testConsultations = TestIds("ConsultationPurchase");
            var testTrips = TestIds("Trip");
            var testCargo = TestIds("Cargo");
            var testOrders = TestIds("ProductOrder");
            var testAi = TestIds("PastilAI");

            // Successful verified money, including a verified receipt moved to the refund queue.
            // Failed attempts, reversals and zero-value wallet-only Payment rows are excluded.
            var receipts = await _db.Payments.AsNoTracking()
                .Where(x => (x.AppliedDate ?? x.CreateDate) >= day && (x.AppliedDate ?? x.CreateDate) < to && x.Amount > 0
                    && (x.GatewayStatus == null || !x.GatewayStatus.StartsWith("TEST_"))
                    && (x.IsSuccess == true || x.GatewayStatus == "REFUNDED_TO_WALLET" || x.GatewayStatus == "REFUND_PENDING_ADMIN"
                        || x.GatewayStatus == "REFUND_REJECTED_ADMIN"))
                .OrderBy(x => x.Id).Take(_options.MaxRowsPerDay + 1)
                .Select(x => new { x.Id, x.Amount, x.UserId, x.IsOnline }).ToListAsync(ct);
            CheckCount(receipts.Count);
            foreach (var payment in receipts)
            {
                var source = "Payment:" + payment.Id;
                var amount = Money(payment.Amount);
                Add(result, _options.FundsAccount, amount, source);
                Add(result, _options.CustomerAccount, -amount, source, User(payment.UserId));
                result.SourceCount++;
            }

            // Purchases and refund credits with business links only redistribute an existing
            // customer balance. Only standalone adjustments create new movements here.
            var adjustments = await _db.Wallets.AsNoTracking()
                .Where(x => !x.Deleted && !x.Painding && x.CreateDate >= day && x.CreateDate < to && x.PaymentId == null
                    && !_db.ReservationRefundRequests.Any(r => r.WalletId == x.Id)
                    && (x.Name == null || !x.Name.StartsWith("OrderCancelRefund:") && !x.Name.StartsWith("OrderItemRefund:")
                        && !x.Name.StartsWith("ConsultationRefund:") && !x.Name.StartsWith("TripCancelRefund:"))
                    && x.ProductOrderId == null && x.ClinicReserveId == null && x.CoachReserveId == null
                    && x.GroomerReserveId == null && x.PansionReserveId == null && x.SchoolReserveId == null
                    && x.ConsultationPurchaseId == null && x.TripId == null && x.CargoId == null && x.PastilAiSubscriptionId == null)
                .OrderBy(x => x.Id).Take(_options.MaxRowsPerDay + 1)
                .Select(x => new { x.Id, x.Amount, x.IsIncrease, x.UserId, x.Name }).ToListAsync(ct);
            CheckCount(adjustments.Count);
            foreach (var adjustment in adjustments)
            {
                var source = "WalletAdjustment:" + adjustment.Id;
                var credit = Money(adjustment.Amount) * (adjustment.IsIncrease ? 1 : -1);
                Add(result, adjustment.Name?.StartsWith("ReferralBonus:", StringComparison.Ordinal) == true
                    ? _options.PromotionAccount : _options.AdjustmentAccount, credit, source);
                Add(result, _options.CustomerAccount, -credit, source, User(adjustment.UserId));
                result.SourceCount++;
            }

            // Promotional tender is not cash, but it funds the customer's purchase. Only
            // consumed credit is expensed; issuing or expiring an unused offer creates no cash.
            var promotions = await _db.ClubPromotionalCreditUsages.AsNoTracking()
                .Where(x => x.CreateDate.AddMinutes(210) >= day && x.CreateDate.AddMinutes(210) < to
                    && !testOrders.Select(id => "product-order:" + id).Contains(x.ReferenceKey)
                    && !testClinics.Select(id => "clinic-reserve:" + id).Contains(x.ReferenceKey)
                    && !testGroomers.Select(id => "groomer-reserve:" + id).Contains(x.ReferenceKey)
                    && !testCoaches.Select(id => "coach-reserve:" + id).Contains(x.ReferenceKey)
                    && !testPansions.Select(id => "pansion-reserve:" + id).Contains(x.ReferenceKey)
                    && !testSchools.Select(id => "school-reserve:" + id).Contains(x.ReferenceKey)
                    && !testConsultations.Select(id => "consultation-purchase:" + id).Contains(x.ReferenceKey)
                    && !testAi.Select(id => "pastil-ai:" + id).Contains(x.ReferenceKey))
                .OrderBy(x => x.Id).Take(_options.MaxRowsPerDay + 1)
                .Select(x => new { x.Id, x.UserId, x.Amount }).ToListAsync(ct);
            CheckCount(promotions.Count);
            foreach (var promotion in promotions)
            {
                var source = "PromotionalCreditUsage:" + promotion.Id;
                var amount = decimal.Round(promotion.Amount, 2, MidpointRounding.AwayFromZero);
                Add(result, _options.PromotionAccount, amount, source);
                Add(result, _options.CustomerAccount, -amount, source, User(promotion.UserId));
                result.SourceCount++;
            }

            await OrdersAsync(result, day, to, ct);
            await CancelledCourierCostsAsync(result, day, to, ct);
            await VenueAsync(result, "ClinicReserve", "clinic", _db.ClinicReserves.AsNoTracking()
                .Where(x => x.IsReserved && !x.IsCancel && x.Status == 2 && !testClinics.Contains(x.Id.ToString()))
                .Select(x => new Sale { Id = x.Id, Date = x.DoneDate ?? x.CreateDate, UserId = x.BookerId,
                    VenueId = x.ClinicId, ProviderId = x.Clinic.ProviderId, Site = x.SiteShare, Partner = x.ProviderShare,
                    Paid = x.PaymentPrice, PaidAt = x.PaidDate ?? x.CreateDate, DebtPaidByWallet = x.DebtPaidByWallet,
                    Debt = x.DebtAmount, DebtPaidAt = x.DebtPaidDate,
                    Commission = x.CommissionPercent, FinalCommission = x.FinalCommissionApplied }), day, to, ct);
            await VenueAsync(result, "GroomerReserve", "groomer", _db.GroomerReserves.AsNoTracking()
                .Where(x => x.IsReserved && !x.IsCancel && x.Status == 2 && !testGroomers.Contains(x.Id.ToString()))
                .Select(x => new Sale { Id = x.Id, Date = x.DoneDate ?? x.CreateDate, UserId = x.BookerId,
                    VenueId = x.GroomerId, ProviderId = x.Groomer.ProviderId, Site = x.SiteShare, Partner = x.ProviderShare,
                    Paid = x.PaymentPrice, PaidAt = x.PaidDate ?? x.CreateDate, DebtPaidByWallet = x.DebtPaidByWallet,
                    Debt = x.DebtAmount, DebtPaidAt = x.DebtPaidDate,
                    Commission = x.CommissionPercent, FinalCommission = x.FinalCommissionApplied }), day, to, ct);
            await VenueAsync(result, "CoachReserve", "coach", _db.CoachReserves.AsNoTracking()
                .Where(x => x.IsReserved && !x.IsCancel && x.Status == 2 && !testCoaches.Contains(x.Id.ToString()))
                .Select(x => new Sale { Id = x.Id, Date = x.DoneDate ?? x.CreateDate, UserId = x.BookerId,
                    VenueId = x.CoachId, ProviderId = x.Coach.ProviderId, Site = x.SiteShare, Partner = x.ProviderShare,
                    Paid = x.PaymentPrice, PaidAt = x.PaidDate ?? x.CreateDate, DebtPaidByWallet = x.DebtPaidByWallet,
                    Debt = x.DebtAmount, DebtPaidAt = x.DebtPaidDate,
                    Commission = x.CommissionPercent, FinalCommission = x.FinalCommissionApplied }), day, to, ct);
            await VenueAsync(result, "PansionReserve", "pansion", _db.PansionReserves.AsNoTracking()
                .Where(x => x.IsReserved && !x.IsCancel && x.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete
                    && !testPansions.Contains(x.Id.ToString()))
                .Select(x => new Sale { Id = x.Id, Date = x.DoneDate ?? x.CreateDate, UserId = x.BookerId,
                    VenueId = x.PansionId, ProviderId = x.Pansion.ProviderId, Site = x.SiteShare, Partner = x.ProviderShare,
                    Paid = x.PaymentPrice, PaidAt = x.CreateDate, DebtPaidByWallet = x.DebtPaidByWallet,
                    Debt = x.DebtAmount, DebtPaidAt = x.DebtPaidDate,
                    Commission = x.CommissionPercent, FinalCommission = x.FinalCommissionApplied }), day, to, ct);
            await VenueAsync(result, "SchoolReserve", "school", _db.SchoolReserves.AsNoTracking()
                .Where(x => x.IsReserved && !x.IsCancel && x.StatusId == (int)SchoolReserveStatusEnum.Complete
                    && !testSchools.Contains(x.Id.ToString()))
                .Select(x => new Sale { Id = x.Id, Date = x.DoneDate ?? x.CreateDate, UserId = x.BookerId,
                    VenueId = x.SchoolCourse.SchoolId, ProviderId = x.SchoolCourse.School.ProviderId, Site = x.SiteShare, Partner = x.ProviderShare,
                    Paid = x.PaymentPrice, PaidAt = x.CreateDate, DebtPaidByWallet = x.DebtPaidByWallet,
                    Debt = x.DebtAmount, DebtPaidAt = x.DebtPaidDate,
                    Commission = x.CommissionPercent, FinalCommission = x.FinalCommissionApplied }), day, to, ct);

            var consultations = await _db.ConsultationPurchases.AsNoTracking()
                .Where(x => x.Status == (int)ConsultationPurchaseStatusEnum.Completed && !testConsultations.Contains(x.Id.ToString()))
                .Select(x => new Sale { Id = x.Id,
                    Date = (x.OnlineSession != null ? x.OnlineSession.EndDate : null) ?? x.ExpireDate ?? x.StartDate ?? x.CreateDate,
                    UserId = x.UserId, ProviderId = x.ProviderId ?? (x.ClinicId != null ? x.Clinic.ProviderId : x.Coach.ProviderId),
                    Site = x.SiteShare, Partner = x.ProviderShare, Paid = x.PaymentPrice })
                .Where(x => x.Date >= day && x.Date < to).OrderBy(x => x.Id).Take(_options.MaxRowsPerDay + 1).ToListAsync(ct);
            CheckCount(consultations.Count);
            foreach (var sale in consultations)
                SaleLines(result, "ConsultationPurchase:" + sale.Id, "ConsultationPurchase", sale.UserId,
                    sale.ProviderId.HasValue ? Provider(sale.ProviderId.Value) : null, sale.Paid, sale.Site, sale.Partner);

            var trips = await _db.Trips.AsNoTracking()
                .Where(x => x.IsPaid && x.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted && !testTrips.Contains(x.Id.ToString())
                    && (x.ProgressUpdateDate ?? x.TripStartDateTime ?? x.CreateDate) >= day
                    && (x.ProgressUpdateDate ?? x.TripStartDateTime ?? x.CreateDate) < to)
                .OrderBy(x => x.Id).Take(_options.MaxRowsPerDay + 1)
                .Select(x => new { x.Id, x.UserId, x.DriverId, x.PaymentPrice, x.SiteShare, x.DriverShare }).ToListAsync(ct);
            CheckCount(trips.Count);
            foreach (var trip in trips)
                SaleLines(result, "Trip:" + trip.Id, "Trip", trip.UserId,
                    trip.DriverId.HasValue ? "driver:" + trip.DriverId.Value : null,
                    trip.PaymentPrice, trip.SiteShare, trip.DriverShare,
                    deliveryDiscount: trip.PaymentPrice == 0 && trip.SiteShare < 0 ? Money(-trip.SiteShare) : 0);

            var ai = await _db.PastilAiSubscriptions.AsNoTracking()
                .Where(x => x.ClubRewardRedemptionId == null && x.PaymentId != null && x.Payment.IsSuccess == true
                    && (x.Payment.GatewayStatus == null || !x.Payment.GatewayStatus.StartsWith("TEST_"))
                    && x.Payment.UserId == x.UserId && x.Payment.CallBackTypeLabel == "PastilAI"
                    && x.Payment.CallBackId == x.Id.ToString() && x.StartDateUtc != null
                    && x.StartDateUtc.Value.AddMinutes(210) >= day && x.StartDateUtc.Value.AddMinutes(210) < to
                    && (x.Status == Entities.Entities.PastilAIField.PastilAiSubscriptionStatus.Active
                        || x.Status == Entities.Entities.PastilAIField.PastilAiSubscriptionStatus.Expired))
                .OrderBy(x => x.Id).Take(_options.MaxRowsPerDay + 1)
                .Select(x => new { x.Id, x.UserId, x.PriceSnapshot }).ToListAsync(ct);
            CheckCount(ai.Count);
            foreach (var subscription in ai)
                SaleLines(result, "PastilAI:" + subscription.Id, "PastilAI", subscription.UserId, null,
                    (double)subscription.PriceSnapshot, (double)subscription.PriceSnapshot, 0);

            var cargo = await _db.Cargoes.AsNoTracking()
                .Where(x => x.IsPaid && x.StatusId == (long)CargoStatusEnum.CargoStatus_Accepted && x.CreateDate >= day && x.CreateDate < to
                    && !testCargo.Contains(x.Id.ToString()))
                .OrderBy(x => x.Id).Take(_options.MaxRowsPerDay + 1)
                .Select(x => new { x.Id, UserId = x.UserPet.UserId, x.PaymentPrice }).ToListAsync(ct);
            CheckCount(cargo.Count);
            foreach (var shipment in cargo)
                SaleLines(result, "Cargo:" + shipment.Id, "Cargo", shipment.UserId, null,
                    shipment.PaymentPrice, shipment.PaymentPrice, 0);

            var settlements = await _db.Settlements.AsNoTracking()
                .Where(x => x.CreateDate >= day && x.CreateDate < to)
                .OrderBy(x => x.Id).Take(_options.MaxRowsPerDay + 1)
                .Select(x => new { x.Id, x.ProviderId, x.StoreId, x.PaidPrice }).ToListAsync(ct);
            CheckCount(settlements.Count);
            foreach (var settlement in settlements)
            {
                var contact = settlement.ProviderId.HasValue ? Provider(settlement.ProviderId.Value)
                    : settlement.StoreId.HasValue ? "store:" + settlement.StoreId.Value : null;
                var amount = Money(settlement.PaidPrice);
                if (amount != 0 && contact == null)
                    throw new HesabfaException("صاحب تسویهٔ " + settlement.Id + " مشخص نیست؛ نگاشت دستی لازم است.");
                var source = "Settlement:" + settlement.Id;
                Add(result, _options.ProviderAccount, amount, source, contact);
                Add(result, _options.FundsAccount, -amount, source);
                result.SourceCount++;
            }
            if (!result.Balanced) throw new HesabfaException("پیش‌نمایش سند تراز نیست؛ هیچ سندی ارسال نشد.");
            return result;
        }

        private async Task VenueAsync(HesabfaDayPreviewDto result, string source, string legacyKind,
            IQueryable<Sale> query, DateTime day, DateTime to, CancellationToken ct)
        {
            // Also read debt-payment days: a debt paid after a prior provider settlement is
            // deliberately not added to the old reserve's shares by ReserveDebtService.
            var rows = await query.Where(x => x.Date >= day && x.Date < to || x.DebtPaidAt >= day && x.DebtPaidAt < to)
                .OrderBy(x => x.Id).Take(_options.MaxRowsPerDay + 1).ToListAsync(ct);
            CheckCount(rows.Count);
            foreach (var sale in rows)
            {
                var nativeKind = source is "ClinicReserve" or "CoachReserve" or "GroomerReserve";
                var baseKey = source + ":" + sale.Id;
                var debtKey = source + "Debt:" + sale.Id;
                var nativeBase = _nativeIncomeSources.Contains(baseKey) || nativeKind && InNativeScope(sale.PaidAt);
                var nativeDebt = _nativeIncomeSources.Contains(debtKey) || nativeKind && InNativeScope(sale.DebtPaidAt);
                // Exclude the entire native cutoff scope, including sources committed AFTER the native snapshot.
                if (nativeBase && (nativeDebt || !sale.DebtPaidByWallet || !sale.DebtPaidAt.HasValue)) continue;
                var key = sale.ProviderId.HasValue ? Provider(sale.ProviderId.Value) : legacyKind + ":" + sale.VenueId;
                var paidDebt = sale.DebtPaidAt.HasValue && sale.DebtPaidByWallet ? Money(sale.Debt) : 0m;
                var includedDebt = Money(sale.Site) + Money(sale.Partner) - Money(sale.Paid);
                if (Math.Abs(includedDebt) > .01m && Math.Abs(includedDebt - paidDebt) > .01m)
                    throw new HesabfaException("جمع سهم‌های رزرو با وجه ثبت‌شده سازگار نیست: " + source + ":" + sale.Id);
                var debtSite = includedDebt > .01m && !sale.FinalCommission
                    ? Money((double)((decimal)sale.Debt * sale.Commission / 100m)) : 0m;
                if (!nativeBase && sale.Date >= day && sale.Date < to)
                    SaleLines(result, source + ":" + sale.Id, source, sale.UserId, key,
                        sale.Paid, sale.Site - (double)debtSite, sale.Partner - (double)(includedDebt - debtSite));
                if (!nativeDebt && paidDebt > 0 && sale.DebtPaidAt >= day && sale.DebtPaidAt < to)
                    SaleLines(result, source + "Debt:" + sale.Id, source, sale.UserId, key,
                        (double)paidDebt, (double)debtSite, (double)(paidDebt - debtSite));
            }
        }

        private async Task CancelledCourierCostsAsync(HesabfaDayPreviewDto result, DateTime day, DateTime to, CancellationToken ct)
        {
            var tests = TestIds("ProductOrder");
            var rows = await _db.Shipments.AsNoTracking().Where(s => s.Provider == Entities.Entities.ShippingField.ShippingProviderEnum.Miare &&
                s.ProviderCost > 0 && s.ProductOrderStore.DeliveryDiscount > 0 && s.ProductOrderStore.ProductOrder.PastilDeliveryDiscount > 0 &&
                s.ProductOrderStore.ProductOrder.IsPaid && !tests.Contains(s.ProductOrderStore.ProductOrderId) &&
                (s.ProductOrderStore.ProductOrder.Deleted || s.ProductOrderStore.ProductOrder.ProductOrderStateId == (long)ProductOrderStateEnum.ProductOrderState_Canceled) &&
                (s.ProductOrderStore.ProductOrder.CancelledDate ?? s.ProductOrderStore.ProductOrder.CreateDate) >= day &&
                (s.ProductOrderStore.ProductOrder.CancelledDate ?? s.ProductOrderStore.ProductOrder.CreateDate) < to)
                .OrderBy(s => s.Id).Take(_options.MaxRowsPerDay + 1).Select(s => new { s.Id, s.ProviderCost }).ToListAsync(ct);
            CheckCount(rows.Count);
            foreach (var row in rows)
            {
                var source = "SponsoredCourierCost:" + row.Id;
                var cost = Money(row.ProviderCost.Value / 10d);
                Add(result, _options.PromotionAccount, cost, source);
                Add(result, _options.DeliveryAccount, -cost, source);
                result.SourceCount++;
            }
        }

        private async Task OrdersAsync(HesabfaDayPreviewDto result, DateTime day, DateTime to, CancellationToken ct)
        {
            var testOrders = TestIds("ProductOrder");
            var orders = await _db.ProductOrders.AsNoTracking()
                .Where(x => x.IsPaid && !x.Deleted && x.UserReceived != false
                    && !testOrders.Contains(x.Id)
                    && x.ProductOrderStatusId == (long)ProductOrderStatusEnum.ProductOrderStatus_Delivered
                    && x.ProductOrderStateId != (long)ProductOrderStateEnum.ProductOrderState_Canceled
                    && (x.UserReceivedDate ?? x.CreateDate) >= day && (x.UserReceivedDate ?? x.CreateDate) < to)
                .OrderBy(x => x.Id).Take(_options.MaxRowsPerDay + 1)
                .Select(x => new { x.Id, x.UserId, x.PaymentPrice, x.SiteShare, x.StoreShare, x.PastilDeliveryDiscount,
                    PaidAt = _db.Payments.Where(p => p.CallBackTypeLabel == "ProductOrder" && p.CallBackId == x.Id
                        && p.UserId == x.UserId && (p.IsSuccess == true || p.GatewayStatus == "REFUNDED_TO_WALLET"
                            || p.GatewayStatus == "REFUND_PENDING_ADMIN" || p.GatewayStatus == "REFUND_REJECTED_ADMIN")
                        && (p.GatewayStatus == null || !p.GatewayStatus.StartsWith("TEST_")))
                        .Max(p => (DateTime?)(p.AppliedDate ?? p.CreateDate)) ?? x.CreateDate }).ToListAsync(ct);
            CheckCount(orders.Count);
            foreach (var order in orders)
            {
                if (_nativeIncomeSources.Contains("ProductOrder:" + order.Id) || InNativeScope(order.PaidAt)) continue;
                var stores = await _db.ProductOrderStores.AsNoTracking().Where(x => !x.Deleted && x.ProductOrderId == order.Id)
                    .Select(x => new { x.StoreId, x.Store.ProviderId, x.DeliveryPrice, x.DeliveryDiscount,
                        ProviderCost = x.Shipment != null && x.Shipment.Provider == Entities.Entities.ShippingField.ShippingProviderEnum.Miare
                            ? x.Shipment.ProviderCost : null }).ToListAsync(ct);
                var partners = stores.Select(x => x.ProviderId.HasValue ? Provider(x.ProviderId.Value) : "store:" + x.StoreId).Distinct().ToList();
                if (partners.Count != 1 && order.StoreShare != 0)
                    throw new HesabfaException("سهم تفکیکی ارائه‌دهندگان سفارش " + order.Id + " ثبت نشده؛ تخصیص حدسی انجام نمی‌شود.");
                var delivery = stores.Sum(x => Money(x.DeliveryPrice));
                var source = "ProductOrder:" + order.Id;
                var costAdjustment = order.PastilDeliveryDiscount > 0 ? stores.Where(s => s.DeliveryDiscount > 0 && s.ProviderCost.HasValue)
                    .Sum(s => Money(s.ProviderCost.Value / 10d) - Money(s.DeliveryPrice)) : 0;
                SaleLines(result, source, "ProductOrder", order.UserId, partners.SingleOrDefault(),
                    order.PaymentPrice, (double)(Money(order.SiteShare) - delivery), order.StoreShare, delivery,
                    Money(order.PastilDeliveryDiscount), costAdjustment);
            }
        }

        private void SaleLines(HesabfaDayPreviewDto result, string source, string service, long userId, string partner,
            double paid, double site, double provider, decimal delivery = 0, decimal deliveryDiscount = 0, decimal deliveryCostAdjustment = 0)
        {
            if (_nativeIncomeSources.Contains(source)) return;
            var customer = Money(paid);
            var siteAmount = Money(site);
            var partnerAmount = Money(provider);
            if (Math.Abs(customer - siteAmount - partnerAmount - delivery) > .01m)
                throw new HesabfaException("جمع سهم‌ها با مبلغ پرداخت‌شده سازگار نیست: " + source);
            if (partnerAmount != 0 && partner == null)
                throw new HesabfaException("ارائه‌دهندهٔ خرید مشخص نیست: " + source);
            // Derive the debit from rounded shares to preserve exact double-entry balance.
            Add(result, _options.CustomerAccount, siteAmount + partnerAmount + delivery, source, User(userId));
            Add(result, _options.ProviderAccount, -partnerAmount, source, partner);
            Add(result, _options.RevenueAccount, -siteAmount - deliveryDiscount, source, service: service);
            Add(result, _options.PromotionAccount, deliveryDiscount + deliveryCostAdjustment, source);
            Add(result, _options.DeliveryAccount, -delivery - deliveryCostAdjustment, source);
            result.SourceCount++;
        }

        private void Add(HesabfaDayPreviewDto result, string account, decimal amount, string source,
            string contact = null, string service = null)
        {
            if (amount == 0) return;
            if (result.Lines.Count >= _options.MaxRowsPerDay)
                throw new HesabfaLedgerLimitException();
            result.Lines.Add(new HesabfaLedgerLine { Account = account, ContactKey = contact,
                Service = service, SignedAmount = amount, Source = source });
        }

        private void CheckCount(int count)
        {
            if (count > _options.MaxRowsPerDay) throw new HesabfaLedgerLimitException();
        }

        private IQueryable<string> TestIds(string source) => _db.Payments.AsNoTracking()
            .Where(x => x.CallBackTypeLabel == source && x.IsSuccess == true && x.GatewayStatus != null && x.GatewayStatus.StartsWith("TEST_"))
            .Select(x => x.CallBackId);

        public static decimal Money(double amount)
        {
            if (double.IsNaN(amount) || double.IsInfinity(amount) || Math.Abs(amount) > 1e15)
                throw new HesabfaException("یک مبلغ نامعتبر در داده‌های مالی پیدا شد.");
            return Math.Round((decimal)amount, 2, MidpointRounding.AwayFromZero);
        }
        private static string User(long id) => "user:" + id.ToString(CultureInfo.InvariantCulture);
        private static string Provider(long id) => "provider:" + id.ToString(CultureInfo.InvariantCulture);
    }
}
