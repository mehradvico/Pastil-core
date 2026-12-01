using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Services.Order.ShippingSrv.Provider;
using Entities.Entities.ShippingField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.ShippingSrv
{
    public sealed class TipaxShipmentService
    {
        private readonly IDataBaseContext _context;
        private readonly IShippingProvider _provider;
        private readonly TipaxApiClient _client;
        private readonly ShippingOptions _options;
        private readonly ILogger<TipaxShipmentService> _logger;
        private IQueryable<Shipment> Shipments => _context.Shipments.AsNoTracking().Where(s => s.Provider == ShippingProviderEnum.Tipax);
        private const string PendingText = "درخواست ثبت شد و نتیجه آن در حال پیگیری از تیپاکس است.";

        public TipaxShipmentService(IDataBaseContext context, IEnumerable<IShippingProvider> providers, TipaxApiClient client,
            IOptions<ShippingOptions> options, ILogger<TipaxShipmentService> logger)
        {
            _context = context;
            _provider = providers.Single(p => p.Provider == ShippingProviderEnum.Tipax);
            _client = client;
            _options = options.Value;
            _logger = logger;
        }

        public async Task<BaseResultDto> RequestAsync(long storeId, long orderStoreId, CancellationToken cancellationToken)
        {
            var query = Shipments.Where(s => s.ProductOrderStoreId == orderStoreId && s.ProductOrderStore.StoreId == storeId
                && !s.ProductOrderStore.Deleted && !s.ProductOrderStore.ProductOrder.Deleted && s.ProductOrderStore.ProductOrder.IsPaid
                && s.ProductOrderStore.ProductOrder.CancelledDate == null && s.ProductOrderStore.ProductOrder.UserReceivedDate == null
                && s.ProductOrderStore.ProductOrder.ProductOrderState.Label != nameof(ProductOrderStateEnum.ProductOrderState_Canceled));
            var shipment = await query.Include(s => s.ProductOrderStore.Store)
                .Include(s => s.ProductOrderStore.ProductOrder.Address).Include(s => s.ShippingQuote).SingleOrDefaultAsync(cancellationToken);
            if (shipment == null)
                return new BaseResultDto(false, Resource.Notification.ShipmentReadyNotAllowed);
            if (shipment.Status != ShipmentStatusEnum.Preparing)
                return ReadyResult(shipment.Status);

            var store = shipment.ProductOrderStore.Store;
            var order = shipment.ProductOrderStore.ProductOrder;
            var address = order.Address;
            if (address == null || !TipaxShippingProvider.MatchesQuotedCities(shipment.ShippingQuote?.ExternalQuoteId, store.CityId, address.CityId))
                return new BaseResultDto(false, "مبدأ یا مقصد با استعلام ثبت‌شده تیپاکس تطابق ندارد. با پشتیبانی تماس بگیرید.");
            var senderMobile = TipaxShippingProvider.SenderMobile(store.Mobile, store.Phone);
            var recipientName = $"{address.FirstName} {address.LastName}".Trim();
            var recipientAddress = ShipmentService.ComposeRecipientAddress(address);
            if (!TipaxShippingProvider.IsDispatchAddressValid(store.Name, senderMobile, store.Address, null, store.Location?.Y, store.Location?.X, true))
                return new BaseResultDto(false, "مشخصات فرستنده، آدرس، موقعیت و موبایل فروشگاه را برای جمع‌آوری با تیپاکس بررسی کنید.");
            if (!TipaxShippingProvider.IsDispatchAddressValid(recipientName, address.Mobile, recipientAddress, address.PostalCode,
                    address.Location?.Y, address.Location?.X, false))
                return new BaseResultDto(false, "مشخصات گیرنده در سفارش برای تیپاکس کامل نیست. با پشتیبانی تماس بگیرید.");
            try { _client.CheckQuoteConfiguration(); }
            catch (TipaxException ex) { return new BaseResultDto(false, ex.Message); }
            var trace = "PST" + shipment.Id.ToString(CultureInfo.InvariantCulture);
            var now = DateTime.UtcNow;

            // The status and trace commit before any provider call. A lost HTTP response,
            // crash, second click or competing server can only trigger a tracking lookup.
            var claimed = await query.Where(s => s.Id == shipment.Id && s.Status == ShipmentStatusEnum.Preparing && s.TipaxTraceCode == null)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, ShipmentStatusEnum.Pending)
                    .SetProperty(s => s.TipaxTraceCode, trace).SetProperty(s => s.ReadyAtUtc, (DateTime?)now)
                    .SetProperty(s => s.SellerConfirmedAtUtc, (DateTime?)now).SetProperty(s => s.RequestedAtUtc, (DateTime?)now), cancellationToken);
            if (claimed == 0)
                return ReadyResult(await Shipments.Where(s => s.Id == shipment.Id).Select(s => s.Status).SingleAsync(cancellationToken));

            // A disconnected seller cannot cancel the in-flight registration or its local completion.
            var completion = CancellationToken.None;
            ShippingProviderShipmentResult result;
            try
            {
                result = await _provider.CreateShipmentAsync(new ShippingProviderShipmentRequest
                {
                    OrderId = order.Id, StoreId = storeId, Provider = ShippingProviderEnum.Tipax, PaymentMode = shipment.PaymentMode,
                    ExternalQuoteId = shipment.ShippingQuote.ExternalQuoteId, TraceCode = trace,
                    PickupName = store.Name, PickupPhone = senderMobile, PickupAddress = store.Address,
                    OriginCityId = store.CityId, OriginLatitude = store.Location?.Y, OriginLongitude = store.Location?.X,
                    RecipientName = recipientName, RecipientMobile = address.Mobile,
                    RecipientAddress = recipientAddress, RecipientPostalCode = address.PostalCode,
                    DestinationCityId = address.CityId, DestinationLatitude = address.Location?.Y, DestinationLongitude = address.Location?.X
                }, completion);
            }
            catch (Exception exception)
            {
                _logger.LogWarning("Tipax registration outcome is unknown for shipment {Id} ({ErrorType}).", shipment.Id, exception.GetType().Name);
                return new BaseResultDto(true, PendingText);
            }

            var pending = Shipments.Where(s => s.Id == shipment.Id && s.TipaxTraceCode == trace);
            if (!string.IsNullOrWhiteSpace(result.CorrelationId) && result.CorrelationId.Length <= 128)
                await pending.Where(s => s.TipaxCorrelationId == null)
                    .ExecuteUpdateAsync(set => set.SetProperty(s => s.TipaxCorrelationId, result.CorrelationId), completion);

            if (!result.IsSuccess && !result.OutcomeUnknown && !result.RegistrationPending)
                await RegistrationFailedAsync(shipment.Id, result.ErrorMessage, completion);
            else if (ValidBarcode(result.TrackingCode))
                await pending.Where(s => s.ExternalShipmentId == null && s.TrackingCode == null &&
                        (s.Status == ShipmentStatusEnum.Pending || s.Status == ShipmentStatusEnum.CancellationPending))
                    .ExecuteUpdateAsync(set => set.SetProperty(s => s.ExternalShipmentId, result.TrackingCode), completion);

            return ReadyResult(await pending.Select(s => s.Status).SingleAsync(completion));
        }

        private static BaseResultDto ReadyResult(ShipmentStatusEnum status) => status switch
        {
            ShipmentStatusEnum.Pending => new BaseResultDto(true, PendingText),
            ShipmentStatusEnum.Accepted or ShipmentStatusEnum.PickedUp or ShipmentStatusEnum.Delivered =>
                new BaseResultDto(true, "مرسوله در تیپاکس ثبت شده است."),
            ShipmentStatusEnum.Failed => new BaseResultDto(false, "تیپاکس درخواست ثبت مرسوله را نپذیرفت. با پشتیبانی تماس بگیرید."),
            _ => new BaseResultDto(false, Resource.Notification.ShipmentReadyNotAllowed)
        };

        private static string Limit(string value, int max) => value?.Length > max ? value[..max] : value;
        internal static bool ValidBarcode(string value) => TipaxApiClient.ValidReference(value);

        private async Task RegistrationFailedAsync(long id, string reason, CancellationToken token)
        {
            var failure = Limit(reason, 1000) ?? "ثبت سفارش در تیپاکس ناموفق بود.";
            await Shipments.Where(s => s.Id == id && s.TrackingCode == null &&
                    (s.Status == ShipmentStatusEnum.Pending || s.Status == ShipmentStatusEnum.CancellationPending))
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.Status,
                        s => s.Status == ShipmentStatusEnum.CancellationPending ? ShipmentStatusEnum.Cancelled : ShipmentStatusEnum.Failed)
                    .SetProperty(s => s.FailureReason, failure).SetProperty(s => s.TipaxStatusAtUtc, (DateTime?)DateTime.UtcNow), token);
        }

        private async Task RegisteredAsync(long id, string barcode, CancellationToken token)
        {
            await Shipments.Where(s => s.Id == id && s.TipaxTraceCode != null && s.TrackingCode == null &&
                    (s.Status == ShipmentStatusEnum.Pending || s.Status == ShipmentStatusEnum.CancellationPending ||
                     s.Status == ShipmentStatusEnum.Failed || s.Status == ShipmentStatusEnum.Cancelled))
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.TrackingCode, barcode).SetProperty(s => s.ExternalShipmentId, barcode)
                    .SetProperty(s => s.Status, s => s.Status == ShipmentStatusEnum.Cancelled || s.Status == ShipmentStatusEnum.CancellationPending
                        ? ShipmentStatusEnum.CancellationPending : ShipmentStatusEnum.Accepted)
                    .SetProperty(s => s.FailureReason, (string)null).SetProperty(s => s.TipaxStatusAtUtc, (DateTime?)DateTime.UtcNow), token);
            await SendPendingCancellationAsync(id, token);
        }

        public async Task<BaseResultDto> CancelBeforeRefundAsync(string orderId, bool seller, CancellationToken token)
        {
            var stores = _context.ProductOrderStores.AsNoTracking().Where(os => os.ProductOrderId == orderId &&
                !os.Deleted && os.ShippingProvider == ShippingProviderEnum.Tipax);
            var ids = await stores.Select(os => (long?)os.Shipment.Id).ToListAsync(token);
            if (ids.Any(id => id == null)) return new BaseResultDto(false, "وضعیت مرسوله تیپاکس مشخص نیست. برای بررسی لغو با پشتیبانی تماس بگیرید.");
            foreach (var id in ids)
                await CancelAsync(id.Value, token, seller);
            if (await stores.AnyAsync(os => os.Shipment.Status != ShipmentStatusEnum.Cancelled &&
                    os.Shipment.Status != ShipmentStatusEnum.Failed, token))
                return new BaseResultDto(false, "لغو مرسوله از طرف تیپاکس تأیید نشده و مبلغ سفارش بازنگشته است. پشتیبانی باید وضعیت مرسوله را پیگیری کند و پس از تأیید تیپاکس دوباره «لغو سفارش» را بزند.");
            return new BaseResultDto(true);
        }

        internal async Task CancelAsync(long id, CancellationToken token, bool seller = false)
        {
            var rows = Shipments.Where(s => s.Id == id && s.Status != ShipmentStatusEnum.Delivered &&
                s.Status != ShipmentStatusEnum.PickedUp && s.Status != ShipmentStatusEnum.Cancelled && s.Status != ShipmentStatusEnum.Failed &&
                (!seller || s.TipaxTraceCode == null));
            await rows.ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, s =>
                    s.TipaxTraceCode == null && s.TrackingCode == null && s.ExternalShipmentId == null
                        ? ShipmentStatusEnum.Cancelled : ShipmentStatusEnum.CancellationPending)
                .SetProperty(s => s.TipaxStatusAtUtc, (DateTime?)DateTime.UtcNow), token);
            if (seller) return;
            await SendPendingCancellationAsync(id, token);
        }

        private async Task SendPendingCancellationAsync(long id, CancellationToken token)
        {
            var rows = Shipments.Where(s => s.Id == id && s.Status == ShipmentStatusEnum.CancellationPending &&
                s.TipaxTraceCode != null && s.TipaxCancelAttemptAtUtc == null && s.TrackingCode != null);
            var barcode = await rows.Select(s => s.TrackingCode).SingleOrDefaultAsync(token);
            if (!ValidBarcode(barcode)) return;
            var now = DateTime.UtcNow;
            if (await rows.ExecuteUpdateAsync(set => set.SetProperty(s => s.TipaxCancelAttemptAtUtc, (DateTime?)now), token) == 0) return;
            var dispatched = Shipments.Where(s => s.Id == id && s.Status == ShipmentStatusEnum.CancellationPending);
            try
            {
                var result = await _provider.CancelShipmentAsync(new ShippingProviderCancelRequest
                {
                    Provider = ShippingProviderEnum.Tipax, TrackingCode = barcode, ExternalShipmentId = barcode
                }, CancellationToken.None);
                if (result.IsSuccess)
                    await dispatched.ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, ShipmentStatusEnum.Cancelled)
                        .SetProperty(s => s.TipaxStatusAtUtc, (DateTime?)DateTime.UtcNow).SetProperty(s => s.FailureReason, (string)null));
                else
                    await dispatched.ExecuteUpdateAsync(set => set.SetProperty(s => s.FailureReason, Limit(result.ErrorMessage, 1000)));
            }
            catch (Exception exception)
            {
                _logger.LogWarning("Tipax cancellation outcome is unknown for shipment {Id} ({ErrorType}).", id, exception.GetType().Name);
            }
        }

        internal async Task RefreshAsync(long id, CancellationToken token)
        {
            var now = DateTime.UtcNow;
            var due = now.AddMinutes(-2);
            var active = Shipments.Where(s => s.Id == id && s.TipaxTraceCode != null &&
                (s.Status == ShipmentStatusEnum.Pending || s.Status == ShipmentStatusEnum.Accepted ||
                 s.Status == ShipmentStatusEnum.PickedUp || s.Status == ShipmentStatusEnum.CancellationPending));
            // Throttle across Hangfire, all replicas and concurrent seller/customer polls.
            if (await active.Where(s => s.TipaxLastCheckedAtUtc == null || s.TipaxLastCheckedAtUtc < due)
                    .ExecuteUpdateAsync(set => set.SetProperty(s => s.TipaxLastCheckedAtUtc, (DateTime?)now), token) == 0) return;
            var shipment = await active.Include(s => s.ProductOrderStore.ProductOrder).SingleOrDefaultAsync(token);
            if (shipment == null) return;
            if (shipment.ProductOrderStore.ProductOrder.CancelledDate != null && shipment.Status != ShipmentStatusEnum.CancellationPending)
                await CancelAsync(id, token);
            var tracked = await _client.TrackAsync(shipment.TipaxTraceCode, shipment.TrackingCode, token);
            if (tracked == null || !ValidBarcode(tracked.TrackingCode) ||
                !string.Equals(tracked.TraceCode, shipment.TipaxTraceCode, StringComparison.OrdinalIgnoreCase) ||
                (shipment.TrackingCode != null && !string.Equals(shipment.TrackingCode, tracked.TrackingCode, StringComparison.OrdinalIgnoreCase))) return;
            await RegisteredAsync(id, tracked.TrackingCode, token);
            var next = CarrierState(tracked.StatusId, tracked.Status);
            var label = Limit(tracked.Status, 200);
            // A late read cannot overwrite a newer poll, a completed cancellation or a delivery.
            var matching = active.Where(s => s.TipaxLastCheckedAtUtc == now &&
                (s.Status != ShipmentStatusEnum.PickedUp || next != ShipmentStatusEnum.Accepted));
            await using var transaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, token);
            var updated = await matching.ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, s =>
                    s.Status == ShipmentStatusEnum.CancellationPending && next != ShipmentStatusEnum.Cancelled && next != ShipmentStatusEnum.Delivered
                        ? ShipmentStatusEnum.CancellationPending : next)
                .SetProperty(s => s.TipaxCarrierStatus, label)
                .SetProperty(s => s.TipaxStatusAtUtc, s => s.TipaxCarrierStatus != label || s.TipaxStatusAtUtc == null ? now : s.TipaxStatusAtUtc)
                .SetProperty(s => s.DeliveredAtUtc, s => next == ShipmentStatusEnum.Delivered ? s.DeliveredAtUtc ?? now : s.DeliveredAtUtc), token);
            if (updated > 0 && (next == ShipmentStatusEnum.Delivered || next == ShipmentStatusEnum.PickedUp))
                await MarkSentAsync(shipment.ProductOrderStore.ProductOrderId, token);
            await transaction.CommitAsync(token);
        }

        internal async Task<Shipment> GetTrackingSnapshotAsync(Shipment snapshot, CancellationToken token)
        {
            if (snapshot.TipaxTraceCode == null || ShipmentLifecycleRules.IsTerminal(snapshot.Status))
                return snapshot;
            try { await RefreshAsync(snapshot.Id, token); }
            catch (Exception exception) when (!token.IsCancellationRequested)
            { _logger.LogWarning("Tipax tracking unavailable for shipment {Id} ({ErrorType}).", snapshot.Id, exception.GetType().Name); }
            return await Shipments.SingleAsync(s => s.Id == snapshot.Id, token);
        }

        private ShipmentStatusEnum CarrierState(int id, string label)
        {
            var text = label?.Trim().Replace('ي', 'ی').Replace('ك', 'ک').Replace('‌', ' ');
            var mapping = _options.Tipax;
            if (mapping.DeliveredStatusIds.Contains(id) || text is "تحویل به گیرنده" or "تحویل شده به گیرنده" or "تحویل گیرنده شد" or "تحویل شد")
                return ShipmentStatusEnum.Delivered;
            if (mapping.CancelledStatusIds.Contains(id) || text is "لغو شده" or "لغو شد" or "ابطال شده" or "باطل شده")
                return ShipmentStatusEnum.Cancelled;
            if (mapping.PickedUpStatusIds.Contains(id) || text is "جمع آوری شد" or "جمع آوری شده" or "در مسیر مقصد" or "در حال توزیع")
                return ShipmentStatusEnum.PickedUp;
            return ShipmentStatusEnum.Accepted;
        }

        private async Task MarkSentAsync(string orderId, CancellationToken token)
        {
            var send = ProductOrderStatusEnum.ProductOrderStatus_Send.ToString();
            var sent = await _context.Codes.Where(c => c.Label == send).Select(c => c.Id).SingleAsync(token);
            var insert = ProductOrderStatusEnum.ProductOrderStatus_Insert.ToString();
            var process = ProductOrderStatusEnum.ProductOrderStatus_Proccess.ToString();
            await _context.ProductOrders.Where(o => o.Id == orderId && o.CancelledDate == null && o.UserReceivedDate == null &&
                    (o.ProductOrderStatus.Label == insert || o.ProductOrderStatus.Label == process) &&
                    !o.ProductOrderStores.Any(os => !os.Deleted && (os.Shipment == null ||
                        (os.Shipment.Status != ShipmentStatusEnum.PickedUp && os.Shipment.Status != ShipmentStatusEnum.Delivered))))
                .ExecuteUpdateAsync(set => set.SetProperty(o => o.ProductOrderStatusId, sent).SetProperty(o => o.SentDate, (DateTime?)DateTime.Now), token);
        }

        public async Task ReconcileAsync(CancellationToken token)
        {
            await Shipments.Where(s => s.Status == ShipmentStatusEnum.Preparing && s.TipaxTraceCode == null &&
                    s.ProductOrderStore.ProductOrder.CancelledDate != null)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, ShipmentStatusEnum.Cancelled)
                    .SetProperty(s => s.TipaxStatusAtUtc, (DateTime?)DateTime.UtcNow), token);
            var cutoff = DateTime.UtcNow.AddMinutes(-2);
            var ids = await Shipments.Where(s => s.TipaxTraceCode != null &&
                (s.Status == ShipmentStatusEnum.Pending || s.Status == ShipmentStatusEnum.Accepted ||
                s.Status == ShipmentStatusEnum.PickedUp || s.Status == ShipmentStatusEnum.CancellationPending) &&
                (s.TipaxLastCheckedAtUtc == null || s.TipaxLastCheckedAtUtc < cutoff))
                .OrderBy(s => s.TipaxLastCheckedAtUtc).ThenBy(s => s.Id).Select(s => s.Id).Take(100).ToListAsync(token);
            foreach (var id in ids)
            {
                try { await RefreshAsync(id, token); }
                catch (Exception exception) when (!token.IsCancellationRequested)
                { _logger.LogWarning("Tipax tracking failed for shipment {Id} ({ErrorType}).", id, exception.GetType().Name); }
            }
        }

        public async Task<bool> ApplyCallbackAsync(TipaxCallback callback, CancellationToken token)
        {
            var trace = callback.TraceCode;
            var correlation = callback.CorrelationId;
            var barcode = callback.TrackingCode;
            var shipment = await Shipments.Where(s => s.TipaxTraceCode != null &&
                    ((trace != null && s.TipaxTraceCode == trace) || (correlation != null && s.TipaxCorrelationId == correlation) ||
                     (barcode != null && (s.TrackingCode == barcode || s.ExternalShipmentId == barcode)))).Take(2).ToListAsync(token);
            // A callback containing only the correlation ID may arrive before the POST returns.
            // Ask for redelivery. The scheduled tracking pass also uses the pre-committed trace.
            if (shipment.Count != 1) return false;
            var row = shipment[0];
            if ((trace != null && !string.Equals(row.TipaxTraceCode, trace, StringComparison.OrdinalIgnoreCase)) ||
                (correlation != null && row.TipaxCorrelationId != null && !string.Equals(correlation, row.TipaxCorrelationId, StringComparison.OrdinalIgnoreCase)) ||
                (barcode != null && row.TrackingCode != null && !string.Equals(barcode, row.TrackingCode, StringComparison.OrdinalIgnoreCase))) return false;
            if (correlation != null && row.TipaxCorrelationId == null)
                await Shipments.Where(s => s.Id == row.Id && s.TipaxCorrelationId == null)
                    .ExecuteUpdateAsync(set => set.SetProperty(s => s.TipaxCorrelationId, correlation), token);
            if (callback.Success == false)
                await RegistrationFailedAsync(row.Id, "تیپاکس ثبت مرسوله را رد کرد.", token);
            else if (ValidBarcode(barcode))
                await RegisteredAsync(row.Id, barcode, token);
            else if (callback.Success == true && ValidBarcode(row.ExternalShipmentId))
                await RegisteredAsync(row.Id, row.ExternalShipmentId, token);
            else
                await RefreshAsync(row.Id, token);
            return true;
        }
    }
}
