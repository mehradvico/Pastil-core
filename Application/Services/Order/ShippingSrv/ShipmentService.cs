using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Enumerable.Message;
using Application.Services.Setting.MessageSenderSrv.Iface;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Order.DeliverySrv;
using Application.Services.Order.ShippingSrv.Dto;
using Application.Services.Order.ShippingSrv.Iface;
using Application.Services.Order.ShippingSrv.Provider;
using Entities.Entities;
using Entities.Entities.ShippingField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.ShippingSrv
{
    public class ShipmentService : IShipmentService
    {
        // متن آدرس گیرنده برای سرویس ارسال: آدرس + طبقه + واحد (اگر ثبت شده باشند)
        public static string ComposeRecipientAddress(Address address)
        {
            if (address == null)
                return null;

            var parts = new List<string> { address.AddressValue };
            if (!string.IsNullOrWhiteSpace(address.Floor))
                parts.Add($"{Resource.Field.Floor} {address.Floor.Trim()}");
            if (!string.IsNullOrWhiteSpace(address.Unit))
                parts.Add($"{Resource.Field.Unit} {address.Unit.Trim()}");

            return string.Join("، ", parts.Where(part => !string.IsNullOrWhiteSpace(part)));
        }

        private readonly IDataBaseContext _context;
        private readonly IReadOnlyDictionary<ShippingProviderEnum, IShippingProvider> _providers;
        private readonly ILogger<ShipmentService> _logger;
        private readonly IPushNotificationService _pushService;
        private readonly ShippingOptions _options;
        private readonly IMessageSenderService _messageSender;
        private readonly TipaxShipmentService _tipax;

        private IQueryable<Shipment> ActiveSellerShipments => _context.Shipments.Where(item =>
            !item.ProductOrderStore.Deleted && !item.ProductOrderStore.ProductOrder.Deleted
            && item.ProductOrderStore.ProductOrder.IsPaid && item.ProductOrderStore.ProductOrder.CancelledDate == null);

        public ShipmentService(
            IDataBaseContext context,
            IEnumerable<IShippingProvider> providers,
            ILogger<ShipmentService> logger,
            IPushNotificationService pushService,
            IOptions<ShippingOptions> options,
            IMessageSenderService messageSender,
            TipaxShipmentService tipax)
        {
            _context = context;
            _providers = providers.ToDictionary(item => item.Provider);
            _logger = logger;
            _pushService = pushService;
            _options = options.Value;
            _messageSender = messageSender;
            _tipax = tipax;
        }

        // These rows and IsPaid are saved by the same payment transaction.
        public async Task StagePaidTipaxShipmentsAsync(ProductOrder order, CancellationToken cancellationToken = default)
        {
            foreach (var store in order.ProductOrderStores.Where(s => !s.Deleted && s.ShippingProvider == ShippingProviderEnum.Tipax))
            {
                var quote = await _context.ShippingQuotes.AsTracking()
                    .SingleOrDefaultAsync(q => q.Id == store.ShippingQuoteId && q.Provider == ShippingProviderEnum.Tipax, cancellationToken);
                var now = DateTime.UtcNow;
                if (quote != null)
                {
                    quote.Status = ShippingQuoteStatusEnum.Used;
                    quote.UsedAtUtc = now;
                }
                _context.Shipments.Add(new Shipment
                {
                    ProductOrderStoreId = store.Id,
                    ShippingQuoteId = quote?.Id,
                    Provider = ShippingProviderEnum.Tipax,
                    PaymentMode = store.ShippingPaymentMode ?? ShippingPaymentModeEnum.Prepaid,
                    Status = ShipmentStatusEnum.Preparing,
                    QuotedPrice = store.ShippingQuotedPrice,
                    ChargedPrice = PastilFreeDeliveryRules.Payable(store.DeliveryPrice, store.DeliveryDiscount),
                    CreatedAtUtc = now
                });
            }
        }

        public async Task CreateForPaidOrderAsync(
            ProductOrder productOrder,
            CancellationToken cancellationToken = default)
        {
            foreach (var orderStore in productOrder.ProductOrderStores ?? Enumerable.Empty<ProductOrderStore>())
            {
                if (!orderStore.ShippingProvider.HasValue ||
                    orderStore.ShippingProvider == ShippingProviderEnum.None || orderStore.ShippingProvider == ShippingProviderEnum.Tipax ||
                    !_providers.TryGetValue(orderStore.ShippingProvider.Value, out var provider))
                    continue;
                if (await _context.Shipments.AnyAsync(
                    item => item.ProductOrderStoreId == orderStore.Id,
                    cancellationToken))
                    continue;

                var quote = orderStore.ShippingQuoteId.HasValue
                    ? await _context.ShippingQuotes.AsTracking().FirstOrDefaultAsync(
                        item => item.Id == orderStore.ShippingQuoteId.Value,
                        cancellationToken)
                    : null;
                var store = orderStore.Store ?? await _context.Stores.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.Id == orderStore.StoreId, cancellationToken);
                var isPastilCourier = orderStore.ShippingProvider == ShippingProviderEnum.Miare;
                var coveredByCourier = isPastilCourier && StoreShippingRules.PastilCourierCovers(store, productOrder.Address);
                if (coveredByCourier && orderStore.ShippingIsExpress)
                {
                    await CreateAwaitingExpressShipmentAsync(productOrder, orderStore, quote, cancellationToken);
                    continue;
                }
                if (coveredByCourier && orderStore.ShippingSlotId.HasValue && orderStore.ShippingSlotDate.HasValue)
                {
                    await CreateAwaitingSellerShipmentAsync(productOrder, orderStore, quote, cancellationToken);
                    continue;
                }

                var shipment = new Shipment
                {
                    ProductOrderStoreId = orderStore.Id,
                    ShippingQuoteId = orderStore.ShippingQuoteId,
                    Provider = orderStore.ShippingProvider.Value,
                    PaymentMode = orderStore.ShippingPaymentMode ?? ShippingPaymentModeEnum.Prepaid,
                    Status = ShipmentStatusEnum.Pending,
                    QuotedPrice = orderStore.ShippingQuotedPrice,
                    ChargedPrice = PastilFreeDeliveryRules.Payable(orderStore.DeliveryPrice, orderStore.DeliveryDiscount),
                    CreatedAtUtc = DateTime.UtcNow
                };
                await _context.Shipments.AddAsync(shipment, cancellationToken);

                try
                {
                    var result = isPastilCourier && !coveredByCourier
                        ? new ShippingProviderShipmentResult { ErrorMessage = Resource.Notification.PastilCourierTehranOnly }
                        : await provider.CreateShipmentAsync(new ShippingProviderShipmentRequest
                        {
                            OrderId = productOrder.Id,
                            StoreId = orderStore.StoreId,
                            Provider = shipment.Provider,
                            PaymentMode = shipment.PaymentMode,
                            ExternalQuoteId = quote?.ExternalQuoteId,
                            RecipientName = $"{productOrder.Address?.FirstName} {productOrder.Address?.LastName}".Trim(),
                            RecipientMobile = productOrder.Address?.Mobile,
                            RecipientAddress = ComposeRecipientAddress(productOrder.Address),
                            PickupName = store?.Name,
                            PickupPhone = string.IsNullOrWhiteSpace(store?.Phone) ? store?.Mobile : store.Phone,
                            OriginLatitude = store?.Location?.Y,
                            OriginLongitude = store?.Location?.X,
                            DestinationLatitude = productOrder.Address?.Location?.Y,
                            DestinationLongitude = productOrder.Address?.Location?.X
                        }, cancellationToken);
                    shipment.Status = result.IsSuccess ? ShipmentStatusEnum.Requested : ShipmentStatusEnum.Failed;
                    shipment.ExternalShipmentId = result.ExternalShipmentId;
                    shipment.TrackingCode = result.TrackingCode;
                    shipment.FailureReason = result.ErrorMessage;
                    shipment.RequestedAtUtc = result.IsSuccess ? DateTime.UtcNow : null;
                }
                catch (Exception exception)
                {
                    shipment.Status = ShipmentStatusEnum.Failed;
                    shipment.FailureReason = exception.Message.Length > 1000
                        ? exception.Message[..1000]
                        : exception.Message;
                }

                if (quote != null)
                {
                    quote.Status = ShippingQuoteStatusEnum.Used;
                    quote.UsedAtUtc = DateTime.UtcNow;
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
        }

        // آدرس مطلق تصویر فروشگاه (آیکن، وگرنه تصویر اصلی): {FileBaseUrl}{Url}/{GuidName}{Extension}؛ نبودن = null (تصویر پیش‌فرض)
        private static string BuildStoreImageUrl(Store store)
        {
            var picture = store?.Icon ?? store?.Picture;
            if (picture == null || string.IsNullOrWhiteSpace(picture.GuidName))
                return null;
            var fileBaseUrl = Application.Common.Helpers.AppSettingsHelper.FileBaseUrl?.TrimEnd('/');
            if (string.IsNullOrWhiteSpace(fileBaseUrl))
                return null;
            var path = $"{picture.Url}/{picture.GuidName}{picture.Extension}".Replace("//", "/");
            return $"{fileBaseUrl}{(path.StartsWith("/") ? path : "/" + path)}";
        }

        private static string NewDeliveryCode() => RandomNumberGenerator.GetInt32(10000, 100000).ToString();

        private static string TehranHm(DateTime utc) => ShippingSlotRules.FormatTime(ShippingSlotRules.ToTehran(utc).TimeOfDay);

        private static DateTime? Utc(DateTime? value) => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null;

        // ساعت کاری فروشگاه‌ها (برای مهلت‌های بازه‌ای). فروشگاه بدون ردیف در نتیجه نیست = همیشه باز.
        private async Task<Dictionary<long, List<(DayOfWeek Day, TimeSpan Open, TimeSpan Close)>>> LoadStoreHoursAsync(
            IReadOnlyCollection<long> storeIds, CancellationToken cancellationToken)
        {
            if (storeIds.Count == 0)
                return new Dictionary<long, List<(DayOfWeek, TimeSpan, TimeSpan)>>();
            var rows = await _context.StoreWorkingHours.AsNoTracking()
                .Where(item => storeIds.Contains(item.StoreId))
                .Select(item => new { item.StoreId, item.DayOfWeek, item.OpenTime, item.CloseTime })
                .ToListAsync(cancellationToken);
            return rows
                .GroupBy(item => item.StoreId)
                .ToDictionary(group => group.Key, group => group.Select(item => (item.DayOfWeek, item.OpenTime, item.CloseTime)).ToList());
        }

        // پرداخت انجام شد؛ فروشنده می‌تواند سفارش را تأیید کند و بک‌اند در شروع بازه پیک می‌گیرد.
        private async Task CreateAwaitingSellerShipmentAsync(
            ProductOrder productOrder,
            ProductOrderStore orderStore,
            ShippingQuote quote,
            CancellationToken cancellationToken)
        {
            var slot = await _context.ShippingSlots.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == orderStore.ShippingSlotId.Value, cancellationToken);
            var date = orderStore.ShippingSlotDate.Value.Date;
            DateTime? start = slot == null ? null : ShippingSlotRules.ToUtc(date, slot.StartTime);
            DateTime? end = slot == null ? null : ShippingSlotRules.ToUtc(date, slot.EndTime);
            var nowUtc = DateTime.UtcNow;
            var deadline = end.HasValue
                ? ShippingSlotRules.ReadyDeadline(end.Value, _options.MinDeliveryMinutes)
                : nowUtc.AddMinutes(_options.SellerConfirmMinutes);

            var shipment = new Shipment
            {
                ProductOrderStoreId = orderStore.Id,
                ShippingQuoteId = orderStore.ShippingQuoteId,
                Provider = ShippingProviderEnum.Miare,
                PaymentMode = orderStore.ShippingPaymentMode ?? ShippingPaymentModeEnum.Prepaid,
                Status = ShipmentStatusEnum.AwaitingSellerConfirm,
                QuotedPrice = orderStore.ShippingQuotedPrice,
                ChargedPrice = PastilFreeDeliveryRules.Payable(orderStore.DeliveryPrice, orderStore.DeliveryDiscount),
                CreatedAtUtc = nowUtc,
                SlotStartUtc = start,
                SlotEndUtc = end,
                SellerConfirmDeadlineUtc = deadline,
                DeliveryCode = NewDeliveryCode()
            };
            await _context.Shipments.AddAsync(shipment, cancellationToken);
            if (quote != null)
            {
                quote.Status = ShippingQuoteStatusEnum.Used;
                quote.UsedAtUtc = nowUtc;
            }
            await _context.SaveChangesAsync(cancellationToken);

            var slotText = start.HasValue && end.HasValue ? $"{TehranHm(start.Value)}-{TehranHm(end.Value)}" : string.Empty;
            await PushToStoreUsersAsync(orderStore.StoreId, PushTypeEnum.PushShipmentAwaitingSeller,
                productOrder.OrderCode, TehranHm(deadline), slotText);
            if (start.HasValue && end.HasValue)
            {
                var requestTime = ShippingSlotRules.ToTehran(start.Value).ToString("yyyy/MM/dd HH:mm", CultureInfo.GetCultureInfo("fa-IR"));
                var recipientMobile = productOrder.Address?.Mobile;
                await SendStoreSmsAsync(MessageTypeEnum.ProductOrderSlotStore, orderStore.StoreId, productOrder.OrderCode,
                    requestTime, string.IsNullOrWhiteSpace(recipientMobile) ? "ثبت‌نشده" : recipientMobile.Trim());
            }
        }

        // گیرندهٔ پیامک Store.Mobile است. شمارهٔ گیرندهٔ بسته فقط توکن متن است.
        private async Task SendStoreSmsAsync(MessageTypeEnum type, long storeId, string orderCode, string timeText,
            string recipientMobile = null)
        {
            try
            {
                var mobile = await _context.Stores.AsNoTracking()
                    .Where(store => store.Id == storeId)
                    .Select(store => store.Mobile)
                    .FirstOrDefaultAsync();
                if (string.IsNullOrWhiteSpace(mobile))
                    return;
                await _messageSender.SendMessageAsync(type, mobile.Trim(), null,
                    token1: orderCode,
                    token2: ShipmentLifecycleRules.ForSmsToken(timeText), token3: recipientMobile);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Store SMS {Type} failed for store {StoreId}, order {OrderCode}.", type, storeId, orderCode);
            }
        }

        // ارسال اکسپرس: پرداخت شد ← مرسوله «منتظر فروشنده» با مهلت کوتاه؛ فروشنده همین الان باید «درخواست پیک» بزند (یک مرحله، بدون روز/بازه).
        // SlotStart/End = «قول تحویل» (از پرداخت تا ۳ ساعت) تا هشدار تأخیر و «آیا تحویل گرفتید؟» همان منطق بازه‌ای کار کند.
        private async Task CreateAwaitingExpressShipmentAsync(
            ProductOrder productOrder,
            ProductOrderStore orderStore,
            ShippingQuote quote,
            CancellationToken cancellationToken)
        {
            var nowUtc = DateTime.UtcNow;
            var express = _options.Express;
            var deadline = ShippingExpressRules.SellerDeadline(nowUtc, express.SellerConfirmMinutes);
            var shipment = new Shipment
            {
                ProductOrderStoreId = orderStore.Id,
                ShippingQuoteId = orderStore.ShippingQuoteId,
                Provider = ShippingProviderEnum.Miare,
                PaymentMode = orderStore.ShippingPaymentMode ?? ShippingPaymentModeEnum.Prepaid,
                Status = ShipmentStatusEnum.AwaitingSellerConfirm,
                QuotedPrice = orderStore.ShippingQuotedPrice,
                ChargedPrice = PastilFreeDeliveryRules.Payable(orderStore.DeliveryPrice, orderStore.DeliveryDiscount),
                CreatedAtUtc = nowUtc,
                SlotStartUtc = nowUtc,
                SlotEndUtc = ShippingExpressRules.PromiseEnd(nowUtc, express.DeliveryMaxHours),
                SellerConfirmDeadlineUtc = deadline,
                ReadyDeadlineUtc = deadline,
                DeliveryCode = NewDeliveryCode(),
                IsExpress = true,
                ExpressSurcharge = quote?.ExpressSurcharge ?? 0
            };
            await _context.Shipments.AddAsync(shipment, cancellationToken);
            if (quote != null)
            {
                quote.Status = ShippingQuoteStatusEnum.Used;
                quote.UsedAtUtc = nowUtc;
            }
            await _context.SaveChangesAsync(cancellationToken);

            var deadlineText = TehranHm(deadline);
            var expressText = ShippingExpressRules.DeliveryText(express.DeliveryMinHours, express.DeliveryMaxHours);
            await PushToStoreUsersAsync(orderStore.StoreId, PushTypeEnum.PushShipmentExpressAwaitingSeller,
                productOrder.OrderCode, deadlineText, string.Empty);
            try
            {
                var store = await _context.Stores.AsNoTracking().FirstOrDefaultAsync(item => item.Id == orderStore.StoreId, cancellationToken);
                // قالب کاوه‌نگار فروشگاه: %token = شماره سفارش، %token2 = مهلت درخواست پیک (ساعت)
                if (!string.IsNullOrWhiteSpace(store?.Mobile))
                    await _messageSender.SendMessageAsync(MessageTypeEnum.ProductOrderExpressStore, store.Mobile.Trim(), null,
                        token1: productOrder.OrderCode, token2: ShipmentLifecycleRules.ForSmsToken(deadlineText));
                // قالب کاوه‌نگار مشتری: %token = نام، %token2 = شماره سفارش، %token3 = «۲ تا ۳ ساعت کاری»
                var user = productOrder.User ?? await _context.Users.AsNoTracking().FirstOrDefaultAsync(item => item.Id == productOrder.UserId, cancellationToken);
                if (!string.IsNullOrWhiteSpace(user?.Mobile))
                    await _messageSender.SendMessageAsync(MessageTypeEnum.ProductOrderExpressUser, user.Mobile, null,
                        token1: Application.Services.Order.CartSrv.AbandonedCartReminderRules.FirstNameOnly(user.FirstName) ?? Resource.Notification.AbandonedCartDefaultCustomerName,
                        token2: productOrder.OrderCode,
                        token3: ShipmentLifecycleRules.ForSmsToken(expressText));
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Express order SMS failed for order {OrderId}.", productOrder.Id);
            }
            await PushToUserAsync(PushTypeEnum.PushOrderExpressUser, productOrder.UserId, productOrder.OrderCode, expressText);
        }

        private async Task PushToStoreUsersAsync(long storeId, PushTypeEnum type, string token1, string token2, string token3)
        {
            try
            {
                var userIds = await _context.Stores.AsNoTracking()
                    .Where(store => store.Id == storeId)
                    .SelectMany(store => store.Users)
                    .Where(user => !user.Deleted && !user.Locked)
                    .Select(user => user.Id)
                    .Distinct()
                    .ToListAsync();
                foreach (var userId in userIds)
                {
                    try { await _pushService.SendPushAsync(type, userId, token1: token1, token2: token2, token3: token3); }
                    catch (Exception exception) { _logger.LogWarning(exception, "Shipment push {Type} failed for user {UserId}.", type, userId); }
                }
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Shipment push {Type} failed for store {StoreId}.", type, storeId);
            }
        }

        public async Task<BaseResultDto<List<SellerShipmentVDto>>> GetAwaitingForStoreAsync(
            long storeId,
            CancellationToken cancellationToken = default)
        {
            var nowUtc = DateTime.UtcNow;
            var rows = await ActiveSellerShipments.AsNoTracking()
                .Where(item => (item.Status == ShipmentStatusEnum.AwaitingSellerConfirm || item.Status == ShipmentStatusEnum.Preparing)
                               && item.ProductOrderStore.StoreId == storeId)
                .OrderBy(item => item.Status == ShipmentStatusEnum.AwaitingSellerConfirm ? item.SellerConfirmDeadlineUtc : item.ReadyDeadlineUtc)
                .Select(item => new
                {
                    item.ProductOrderStoreId,
                    item.ProductOrderStore.ProductOrderId,
                    item.ProductOrderStore.ProductOrder.OrderCode,
                    item.Provider,
                    item.IsExpress,
                    item.Status,
                    item.SlotStartUtc,
                    item.SlotEndUtc,
                    item.SellerConfirmDeadlineUtc,
                    item.ReadyDeadlineUtc
                })
                .ToListAsync(cancellationToken);

            var storeHours = (await LoadStoreHoursAsync(new[] { storeId }, cancellationToken)).GetValueOrDefault(storeId);
            var list = rows.Select(row =>
            {
                var opensAt = ShippingSlotRules.CourierRequestOpensAtUtc(row.Provider, row.IsExpress, row.SlotStartUtc);
                var requestAt = opensAt.HasValue && opensAt.Value > nowUtc ? opensAt.Value : nowUtc;
                return new SellerShipmentVDto
                {
                    ProductOrderStoreId = row.ProductOrderStoreId,
                    ProductOrderId = row.ProductOrderId,
                    OrderCode = row.OrderCode,
                    Provider = row.Provider.ToString(),
                    Status = row.Status,
                    IsExpress = row.IsExpress,
                    Step = row.Status == ShipmentStatusEnum.AwaitingSellerConfirm ? 1 : 2,
                    SlotStartUtc = Utc(row.SlotStartUtc),
                    SlotEndUtc = Utc(row.SlotEndUtc),
                    SellerConfirmDeadlineUtc = row.Status == ShipmentStatusEnum.AwaitingSellerConfirm
                        ? Utc(ShippingSlotRules.ScheduledCourierDeadlineUtc(row.Provider, row.IsExpress, row.SlotEndUtc, row.ReadyDeadlineUtc,
                            _options.MinDeliveryMinutes) ?? row.SellerConfirmDeadlineUtc)
                        : null,
                    ReadyDeadlineUtc = Utc(row.ReadyDeadlineUtc ?? (row.SlotEndUtc.HasValue
                        ? ShippingSlotRules.ReadyDeadline(row.SlotEndUtc.Value, _options.MinDeliveryMinutes) : null)),
                    CourierRequestOpensAtUtc = opensAt,
                    IsCourierRequestAutomatic = opensAt.HasValue && row.SlotEndUtc.HasValue,
                    PlannedPickupUtc = row.Provider == ShippingProviderEnum.Tipax ? null : row.IsExpress
                        ? ShippingSlotRules.ExpressPickup(nowUtc, _options.Express.PickupLeadMinutes)
                        : ShippingSlotRules.NextOpenAtOrAfter(
                            ShippingSlotRules.DefaultPickup(row.SlotStartUtc ?? requestAt, requestAt, _options.PickupLeadMinutes), storeHours)
                };
            }).ToList();
            return new BaseResultDto<List<SellerShipmentVDto>>(true, list);
        }

        // پذیرش سفارش بازه‌ای مرحلهٔ آماده‌سازی را شروع می‌کند. درخواست پیک در Ready انجام می‌شود.
        public async Task<BaseResultDto> ConfirmBySellerAsync(
            long storeId,
            long productOrderStoreId,
            CancellationToken cancellationToken = default)
        {
            var shipment = await ActiveSellerShipments
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.ProductOrderStoreId == productOrderStoreId
                                             && item.ProductOrderStore.StoreId == storeId, cancellationToken);
            if (shipment?.Provider == ShippingProviderEnum.Tipax)
                return await _tipax.RequestAsync(storeId, productOrderStoreId, cancellationToken);
            if (shipment?.Status is ShipmentStatusEnum.Requested or ShipmentStatusEnum.Accepted or ShipmentStatusEnum.PickedUp or ShipmentStatusEnum.Delivered)
                return new BaseResultDto(true, Resource.Notification.ShipmentConfirmedSuccessfully);
            if (shipment == null || (shipment.Status != ShipmentStatusEnum.AwaitingSellerConfirm && shipment.Status != ShipmentStatusEnum.Preparing))
                return new BaseResultDto(false, Resource.Notification.ShipmentConfirmNotAllowed);

            var nowUtc = DateTime.UtcNow;
            if (shipment.Provider != ShippingProviderEnum.Miare || shipment.IsExpress)
                return await DispatchCourierAsync(storeId, productOrderStoreId, scheduled: false, cancellationToken);

            var deadline = ScheduledCourierDeadline(shipment);
            if (!deadline.HasValue || !shipment.SlotStartUtc.HasValue)
                return new BaseResultDto(false, Resource.Notification.ShipmentPickupTimeInvalid);
            if (nowUtc >= deadline.Value)
                return new BaseResultDto(false, Resource.Notification.ShipmentConfirmExpired);

            var activeShipment = ActiveSellerShipments.Where(item => item.Id == shipment.Id
                && item.ProductOrderStore.ProductOrder.CancelRequestDate == null);
            var confirmed = await activeShipment.Where(item => (item.Status == ShipmentStatusEnum.AwaitingSellerConfirm
                    || (item.Status == ShipmentStatusEnum.Preparing && item.SellerConfirmedAtUtc == null))
                    && (item.ReadyDeadlineUtc ?? deadline.Value) > nowUtc)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(item => item.Status, ShipmentStatusEnum.Preparing)
                    .SetProperty(item => item.SellerConfirmedAtUtc, item => item.SellerConfirmedAtUtc ?? nowUtc)
                    .SetProperty(item => item.SellerConfirmDeadlineUtc, item => item.ReadyDeadlineUtc ?? deadline.Value)
                    .SetProperty(item => item.ReadyDeadlineUtc, item => item.ReadyDeadlineUtc ?? deadline.Value)
                    .SetProperty(item => item.FailureReason, (string)null), cancellationToken);
            if (confirmed == 0 && !await activeShipment.AnyAsync(item =>
                item.Status == ShipmentStatusEnum.Preparing || item.Status == ShipmentStatusEnum.Requested, cancellationToken))
                return new BaseResultDto(false, Resource.Notification.ShipmentConfirmNotAllowed);

            return new BaseResultDto(true, Resource.Notification.ShipmentScheduledOrderConfirmed);
        }

        // کلاینت‌های قبلی همچنان می‌توانند Ready بزنند؛ ارسال بازه‌ای از همین مسیر فقط تأیید می‌شود.
        public Task<BaseResultDto> MarkReadyBySellerAsync(long storeId, long productOrderStoreId,
            CancellationToken cancellationToken = default) => ConfirmBySellerAsync(storeId, productOrderStoreId, cancellationToken);

        private DateTime? ScheduledCourierDeadline(Shipment shipment) => ShippingSlotRules.ScheduledCourierDeadlineUtc(
            shipment.Provider, shipment.IsExpress, shipment.SlotEndUtc, shipment.ReadyDeadlineUtc, _options.MinDeliveryMinutes);

        private async Task<BaseResultDto> DispatchCourierAsync(
            long storeId,
            long productOrderStoreId,
            bool scheduled,
            CancellationToken cancellationToken)
        {
            var shipment = await ActiveSellerShipments
                .Include(item => item.ProductOrderStore).ThenInclude(item => item.ProductOrder).ThenInclude(item => item.Address).ThenInclude(item => item.City)
                .Include(item => item.ShippingQuote)
                .AsTracking()
                .FirstOrDefaultAsync(item => item.ProductOrderStoreId == productOrderStoreId
                                             && item.ProductOrderStore.StoreId == storeId, cancellationToken);
            var isExpress = shipment != null && shipment.IsExpress;
            if (shipment?.Provider == ShippingProviderEnum.Tipax)
                return await _tipax.RequestAsync(storeId, productOrderStoreId, cancellationToken);
            if (shipment?.Status == ShipmentStatusEnum.Requested)
                return new BaseResultDto(true, Resource.Notification.ShipmentConfirmedSuccessfully);
            if (shipment == null || !(shipment.Status == ShipmentStatusEnum.Preparing
                                      || shipment.Status == ShipmentStatusEnum.AwaitingSellerConfirm))
                return new BaseResultDto(false, Resource.Notification.ShipmentReadyNotAllowed);

            var nowUtc = DateTime.UtcNow;
            var scheduledDeadline = ScheduledCourierDeadline(shipment);
            if (scheduled)
            {
                var opensAt = ShippingSlotRules.CourierRequestOpensAtUtc(shipment.Provider, isExpress, shipment.SlotStartUtc);
                if (shipment.Status != ShipmentStatusEnum.Preparing || !shipment.SellerConfirmedAtUtc.HasValue
                    || !opensAt.HasValue || nowUtc < opensAt.Value || !scheduledDeadline.HasValue
                    || nowUtc >= scheduledDeadline.Value)
                    return new BaseResultDto(false, Resource.Notification.ShipmentReadyNotAllowed);
            }
            else if (shipment.Provider == ShippingProviderEnum.Miare && !isExpress)
                return new BaseResultDto(false, Resource.Notification.ShipmentReadyNotAllowed);
            if (shipment.Status == ShipmentStatusEnum.AwaitingSellerConfirm && shipment.SellerConfirmDeadlineUtc.HasValue
                && nowUtc > shipment.SellerConfirmDeadlineUtc.Value)
                return new BaseResultDto(false, Resource.Notification.ShipmentConfirmExpired);
            var slotEnd = shipment.SlotEndUtc ?? nowUtc.AddHours(4);
            var slotStart = shipment.SlotStartUtc ?? nowUtc;
            var readyDeadline = isExpress
                ? shipment.SellerConfirmDeadlineUtc ?? ShippingExpressRules.SellerDeadline(shipment.CreatedAtUtc, _options.Express.SellerConfirmMinutes)
                : scheduledDeadline ?? shipment.ReadyDeadlineUtc ?? ShippingSlotRules.ReadyDeadline(slotEnd, _options.MinDeliveryMinutes);
            if (nowUtc > readyDeadline)
                return new BaseResultDto(false, Resource.Notification.ShipmentReadyExpired);

            // اکسپرس: پیک بعد از PickupLeadMinutes (میاره pickup.deadline گذشته نمی‌پذیرد)؛ بازه‌ای: ساعت آمدن پیک هیچ‌وقت خارج از
            // ساعت کاری فروشگاه نیست. ثبت درخواست در شروع بازه است و رسیدن پیک زمان جداگانه دارد.
            var pickup = isExpress
                ? ShippingSlotRules.ExpressPickup(nowUtc, _options.Express.PickupLeadMinutes)
                : ShippingSlotRules.NextOpenAtOrAfter(
                    ShippingSlotRules.DefaultPickup(slotStart, nowUtc, _options.PickupLeadMinutes),
                    (await LoadStoreHoursAsync(new[] { storeId }, cancellationToken)).GetValueOrDefault(storeId));
            // مهلت «آماده تحویل» (ReadyDeadline) خودش MinPickupFromNow دقیقه زودتر از «آخرین ساعت تحویل به پیک» است؛ پس تا آخرین لحظه‌ی مهلت
            // pickup = الان + ۳۰ دقیقه هنوز مجاز است (قبلاً دکمه در نیم‌ساعت آخرِ مهلتِ نمایش‌داده‌شده رد می‌شد).
            if (!isExpress && pickup > readyDeadline.AddMinutes(ShippingSlotRules.MinPickupFromNowMinutes))
                return new BaseResultDto(false, Resource.Notification.ShipmentPickupTimeInvalid);

            if (!_providers.TryGetValue(shipment.Provider, out var provider))
                return new BaseResultDto(false, Resource.Notification.ShipmentCourierRequestFailed);

            var orderStore = shipment.ProductOrderStore;
            var productOrder = orderStore.ProductOrder;
            var store = await _context.Stores.AsNoTracking().Include(item => item.Icon).Include(item => item.Picture)
                .FirstOrDefaultAsync(item => item.Id == orderStore.StoreId, cancellationToken);

            if (shipment.Provider == ShippingProviderEnum.Miare && !StoreShippingRules.PastilCourierCovers(store, productOrder.Address))
                return new BaseResultDto(false, Resource.Notification.PastilCourierTehranOnly);

            // اکسپرس: سطح boost همین لحظه از میاره (GET /boost-levels/) گرفته می‌شود؛ بدون سطح/Boost غیرفعال = سفر بدون boost
            (int Level, double Amount)? boost = null;
            if (isExpress && _options.Express.UseBoost && provider is IBoostCapableShippingProvider boostProvider)
            {
                var levels = await boostProvider.GetBoostLevelsAsync(cancellationToken);
                boost = ShippingExpressRules.ChooseBoost(levels.Select(item => (item.Level, item.Amount)).ToList(), _options.Express.BoostLevel);
            }

            if (scheduled)
            {
                // ثبت پیش از تماس با میاره، تا اجرای هم‌زمان یا قطع ارتباط سفر تکراری نسازد.
                var claimed = await ActiveSellerShipments.Where(item => item.Id == shipment.Id
                        && item.Status == ShipmentStatusEnum.Preparing && item.SellerConfirmedAtUtc != null
                        && item.ExternalShipmentId == null && item.ProductOrderStore.ProductOrder.CancelRequestDate == null
                        && (item.ReadyDeadlineUtc ?? scheduledDeadline.Value) > nowUtc
                        && (item.FailureReason == null || !item.FailureReason.StartsWith(ShipmentLifecycleRules.ScheduledCourierDispatchPrefix)))
                    .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.FailureReason,
                        ShipmentLifecycleRules.ScheduledCourierDispatchPending), cancellationToken);
                if (claimed == 0)
                    return new BaseResultDto(false, Resource.Notification.ShipmentReadyNotAllowed);
                await _context.Entry(shipment).ReloadAsync(cancellationToken);
            }
            try
            {
                var result = await provider.CreateShipmentAsync(new ShippingProviderShipmentRequest
                {
                    OrderId = productOrder.Id,
                    BoostLevel = boost?.Level,
                    PickupImageUrl = BuildStoreImageUrl(store),
                    BillNumber = $"{productOrder.Id}-{orderStore.Id}",
                    StoreId = orderStore.StoreId,
                    Provider = shipment.Provider,
                    PaymentMode = shipment.PaymentMode,
                    ExternalQuoteId = shipment.ShippingQuote?.ExternalQuoteId,
                    RecipientName = $"{productOrder.Address?.FirstName} {productOrder.Address?.LastName}".Trim(),
                    RecipientMobile = productOrder.Address?.Mobile,
                    RecipientAddress = ComposeRecipientAddress(productOrder.Address),
                    PickupName = store?.Name,
                    PickupPhone = string.IsNullOrWhiteSpace(store?.Phone) ? store?.Mobile : store.Phone,
                    PickupAddress = store?.Address,
                    OriginLatitude = store?.Location?.Y,
                    OriginLongitude = store?.Location?.X,
                    DestinationLatitude = productOrder.Address?.Location?.Y,
                    DestinationLongitude = productOrder.Address?.Location?.X,
                    PickupDeadlineUtc = pickup,
                    LatestPickupDeadlineUtc = scheduled ? readyDeadline.AddMinutes(ShippingSlotRules.MinPickupFromNowMinutes) : null,
                    DeliveryCode = shipment.DeliveryCode
                }, cancellationToken);

                if (!result.IsSuccess)
                {
                    shipment.FailureReason = !scheduled ? Truncate(result.ErrorMessage)
                        : result.OutcomeUnknown ? ShipmentLifecycleRules.ScheduledCourierDispatchPending
                        : Truncate(ShipmentLifecycleRules.ScheduledCourierDispatchRejected + result.ErrorMessage);
                    await _context.SaveChangesAsync(cancellationToken);
                    return new BaseResultDto(false, Resource.Notification.ShipmentCourierRequestFailed);
                }

                shipment.Status = ShipmentStatusEnum.Requested;
                shipment.ExternalShipmentId = result.ExternalShipmentId;
                shipment.TrackingCode = result.TrackingCode;
                shipment.FailureReason = null;
                shipment.RequestedAtUtc = nowUtc;
                shipment.ReadyAtUtc = nowUtc;
                // اگر میاره «deadline_too_soon» داد و provider با مهلت دیرتر ساخت، همان مهلت واقعی ذخیره می‌شود
                shipment.PickupDeadlineUtc = result.PickupDeadlineUtc ?? pickup;
                shipment.SellerConfirmedAtUtc ??= nowUtc;
                if (isExpress)
                {
                    shipment.BoostLevel = result.BoostApplied ? boost?.Level : null;
                    shipment.BoostAmount = result.BoostApplied ? boost?.Amount : null;
                    if (boost.HasValue && !result.BoostApplied)
                        _logger.LogWarning("Express shipment {ShipmentId}: Miare did not apply boost level {Level}; trip created without boost.", shipment.Id, boost.Value.Level);
                }
                await _context.SaveChangesAsync(cancellationToken);
                return new BaseResultDto(true, Resource.Notification.ShipmentConfirmedSuccessfully);
            }
            catch (Exception exception)
            {
                if (scheduled)
                {
                    await _context.Entry(shipment).ReloadAsync(CancellationToken.None);
                    throw;
                }
                shipment.FailureReason = Truncate(exception.Message);
                await _context.SaveChangesAsync(cancellationToken);
                _logger.LogWarning(exception, "Miare trip creation failed for ProductOrderStore {Id}.", productOrderStoreId);
                return new BaseResultDto(false, Resource.Notification.ShipmentCourierRequestFailed);
            }
        }

        public async Task<BaseResultDto<List<AdminShipmentVDto>>> GetForOrderAsync(
            string productOrderId,
            CancellationToken cancellationToken = default)
        {
            var rows = await _context.Shipments.AsNoTracking()
                .Where(item => item.ProductOrderStore.ProductOrderId == productOrderId)
                .OrderBy(item => item.Id)
                .Select(item => new
                {
                    Shipment = item,
                    item.ProductOrderStore.StoreId,
                    StoreName = item.ProductOrderStore.Store.Name,
                    StoreLat = (double?)item.ProductOrderStore.Store.Location.Y,
                    StoreLng = (double?)item.ProductOrderStore.Store.Location.X,
                    DestLat = (double?)item.ProductOrderStore.ProductOrder.Address.Location.Y,
                    DestLng = (double?)item.ProductOrderStore.ProductOrder.Address.Location.X
                })
                .ToListAsync(cancellationToken);

            static bool UsablePoint(double? lat, double? lng) => lat.HasValue && lng.HasValue && ShipmentCourierRules.IsUsable(lat.Value, lng.Value);

            // آخرین ۶۰ رویدادِ هر مرسوله (یک سفارش چند مرسوله‌ی کم دارد؛ سقف کل ۳۰۰)
            var shipmentIds = rows.Select(row => row.Shipment.Id).ToList();
            var eventRows = shipmentIds.Count == 0
                ? new List<ShipmentEvent>()
                : await _context.ShipmentEvents.AsNoTracking()
                    .Where(item => shipmentIds.Contains(item.ShipmentId))
                    .OrderByDescending(item => item.Id)
                    .Take(300)
                    .ToListAsync(cancellationToken);
            var eventsByShipment = eventRows
                .GroupBy(item => item.ShipmentId)
                .ToDictionary(group => group.Key, group => group.Take(60).OrderBy(item => item.Id).Select(item => new AdminShipmentEventVDto
                {
                    Id = item.Id,
                    State = item.State,
                    ReceivedAtUtc = DateTime.SpecifyKind(item.ReceivedAtUtc, DateTimeKind.Utc),
                    CourierName = item.CourierName,
                    Latitude = item.Latitude,
                    Longitude = item.Longitude,
                    PayloadJson = item.PayloadJson
                }).ToList());

            var list = rows.Select(row => new AdminShipmentVDto
            {
                CourierName = row.Shipment.CourierName,
                CourierPhone = row.Shipment.CourierPhone,
                CourierLatitude = row.Shipment.CourierLatitude,
                CourierLongitude = row.Shipment.CourierLongitude,
                CourierLocationAtUtc = Utc(row.Shipment.CourierLocationAtUtc),
                LastMiareState = row.Shipment.LastMiareState,
                LastMiareEventAtUtc = Utc(row.Shipment.LastMiareEventAtUtc),
                StoreLatitude = UsablePoint(row.StoreLat, row.StoreLng) ? row.StoreLat : null,
                StoreLongitude = UsablePoint(row.StoreLat, row.StoreLng) ? row.StoreLng : null,
                DestinationLatitude = UsablePoint(row.DestLat, row.DestLng) ? row.DestLat : null,
                DestinationLongitude = UsablePoint(row.DestLat, row.DestLng) ? row.DestLng : null,
                Events = eventsByShipment.TryGetValue(row.Shipment.Id, out var events) ? events : new List<AdminShipmentEventVDto>(),
                Id = row.Shipment.Id,
                ProductOrderStoreId = row.Shipment.ProductOrderStoreId,
                StoreId = row.StoreId,
                StoreName = row.StoreName,
                Provider = row.Shipment.Provider.ToString(),
                Status = (int)row.Shipment.Status,
                StatusKey = row.Shipment.Status.ToString(),
                IsExpress = row.Shipment.IsExpress,
                QuotedPrice = row.Shipment.QuotedPrice,
                ChargedPrice = row.Shipment.ChargedPrice,
                ProviderCostToman = row.Shipment.ProviderCost / 10d,
                FailureReason = row.Shipment.FailureReason,
                TrackingCode = row.Shipment.TrackingCode,
                CorrelationId = row.Shipment.TipaxCorrelationId,
                TraceCode = row.Shipment.TipaxTraceCode,
                CarrierStatus = row.Shipment.TipaxCarrierStatus,
                ExternalShipmentId = row.Shipment.ExternalShipmentId,
                CreatedAtUtc = DateTime.SpecifyKind(row.Shipment.CreatedAtUtc, DateTimeKind.Utc),
                SellerConfirmDeadlineUtc = Utc(ScheduledCourierDeadline(row.Shipment) ?? row.Shipment.SellerConfirmDeadlineUtc),
                ReadyDeadlineUtc = Utc(row.Shipment.ReadyDeadlineUtc),
                PickupDeadlineUtc = Utc(row.Shipment.PickupDeadlineUtc),
                RequestedAtUtc = Utc(row.Shipment.RequestedAtUtc),
                SellerConfirmedAtUtc = Utc(row.Shipment.SellerConfirmedAtUtc),
                ReadyAtUtc = Utc(row.Shipment.ReadyAtUtc),
                DeliveredAtUtc = Utc(row.Shipment.DeliveredAtUtc),
                DisputeReportedAtUtc = Utc(row.Shipment.DisputeReportedAtUtc),
                SlotStartUtc = Utc(row.Shipment.SlotStartUtc),
                SlotEndUtc = Utc(row.Shipment.SlotEndUtc),
                CanExtendSellerDeadline = row.Shipment.Provider != ShippingProviderEnum.Tipax && ShipmentDeadlineRules.CanExtend(row.Shipment.Status, row.Shipment.FailureReason)
            }).ToList();
            return new BaseResultDto<List<AdminShipmentVDto>>(true, list);
        }

        // ادمین مهلت فروشنده را تمدید می‌کند. منتظر تأیید/اکسپرس: SellerConfirmDeadlineUtc؛ در حال آماده‌سازی (بازه‌ای): ReadyDeadlineUtc.
        // مرسوله‌ای که فقط به‌خاطر پایان مهلت ناموفق شده احیا می‌شود (و درخواست لغوِ خودکارِ سفارش برداشته می‌شود) تا فروشنده دوباره
        // «درخواست پیک» بزند. به فروشنده پوش «مهلت جدید» می‌رود (همان پوش ثبت سفارش).
        public async Task<BaseResultDto> ExtendSellerDeadlineAsync(
            long shipmentId,
            int minutes,
            long adminUserId,
            CancellationToken cancellationToken = default)
        {
            if (!ShipmentDeadlineRules.IsValidMinutes(minutes))
                return new BaseResultDto(false, string.Format(Resource.Pattern.ShipmentExtendMinutesInvalid,
                    ShipmentDeadlineRules.MinExtendMinutes, ShipmentDeadlineRules.MaxExtendMinutes));

            await using var extensionTransaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
            var shipment = await _context.Shipments
                .Include(item => item.ProductOrderStore).ThenInclude(item => item.ProductOrder)
                .AsTracking()
                .FirstOrDefaultAsync(item => item.Id == shipmentId, cancellationToken);
            if (shipment == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (shipment.Provider == ShippingProviderEnum.Tipax || !ShipmentDeadlineRules.CanExtend(shipment.Status, shipment.FailureReason))
                return new BaseResultDto(false, Resource.Notification.ShipmentExtendNotAllowed);

            var nowUtc = DateTime.UtcNow;
            var orderStore = shipment.ProductOrderStore;
            var productOrder = orderStore.ProductOrder;
            var previousStatus = shipment.Status;
            var statusIds = await GetStatusIdsAsync(cancellationToken);
            if (adminUserId <= 0 || !productOrder.IsPaid || productOrder.Deleted || productOrder.CancelledDate != null ||
                productOrder.ProductOrderStateId == statusIds.Canceled || productOrder.UserReceivedDate != null)
                return new BaseResultDto(false, "سفارش پرداخت‌نشده، لغوشده یا تحویل‌شده قابل تمدید نیست.");
            DateTime newDeadline;

            var scheduledDeadline = ScheduledCourierDeadline(shipment);
            if (scheduledDeadline.HasValue)
            {
                newDeadline = ShipmentDeadlineRules.NewDeadline(scheduledDeadline, nowUtc, minutes);
                shipment.ReadyDeadlineUtc = newDeadline;
                shipment.SellerConfirmDeadlineUtc = newDeadline;
                shipment.FailureReason = null;
            }
            else if (shipment.Status == ShipmentStatusEnum.Preparing)
            {
                newDeadline = ShipmentDeadlineRules.NewDeadline(shipment.ReadyDeadlineUtc, nowUtc, minutes);
                shipment.ReadyDeadlineUtc = newDeadline;
                shipment.ReadyReminderSentAtUtc = null;
            }
            else
            {
                newDeadline = ShipmentDeadlineRules.NewDeadline(shipment.SellerConfirmDeadlineUtc, nowUtc, minutes);
                shipment.SellerConfirmDeadlineUtc = newDeadline;
                shipment.SellerReminderSentAtUtc = null;
                shipment.SellerNotReadyAdminNotifiedAtUtc = null;
                shipment.FailureReason = null;
            }
            if (previousStatus == ShipmentStatusEnum.Failed)
            {
                shipment.Status = ShipmentStatusEnum.AwaitingSellerConfirm;
                if (productOrder.CancelRequestDate != null &&
                    string.Equals(productOrder.AdminDescription, Resource.Notification.ShipmentSellerConfirmExpiredNote, StringComparison.Ordinal))
                {
                    productOrder.CancelRequestDate = null;
                    productOrder.AdminDescription = null;
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
            await extensionTransaction.CommitAsync(cancellationToken);
            _logger.LogInformation(
                "Admin {AdminUserId} extended the seller deadline of shipment {ShipmentId} (order {OrderCode}) by {Minutes} min; status {Previous} -> {Current}; new deadline {Deadline:O}.",
                adminUserId, shipment.Id, productOrder.OrderCode, minutes, previousStatus, shipment.Status, newDeadline);

            if (shipment.Status == ShipmentStatusEnum.AwaitingSellerConfirm)
            {
                var slotText = shipment.SlotStartUtc.HasValue && shipment.SlotEndUtc.HasValue
                    ? $"{TehranHm(shipment.SlotStartUtc.Value)}-{TehranHm(shipment.SlotEndUtc.Value)}"
                    : string.Empty;
                if (shipment.IsExpress)
                    await PushToStoreUsersAsync(orderStore.StoreId, PushTypeEnum.PushShipmentExpressAwaitingSeller,
                        productOrder.OrderCode, TehranHm(newDeadline), string.Empty);
                else
                    await PushToStoreUsersAsync(orderStore.StoreId, PushTypeEnum.PushShipmentAwaitingSeller,
                        productOrder.OrderCode, TehranHm(newDeadline), slotText);
            }

            return new BaseResultDto(true, string.Format(Resource.Pattern.ShipmentDeadlineExtendedTo, TehranHm(newDeadline)));
        }

        private static string Truncate(string value) =>
            string.IsNullOrEmpty(value) || value.Length <= 1000 ? value : value[..1000];

        public async Task ProcessScheduledCourierActionsAsync(CancellationToken cancellationToken = default)
        {
            var nowUtc = DateTime.UtcNow;
            var reminderHorizon = nowUtc.AddHours(1);
            var active = ActiveSellerShipments.Where(item => item.Provider == ShippingProviderEnum.Miare && !item.IsExpress
                && item.SlotStartUtc <= reminderHorizon && item.SlotEndUtc != null && item.ExternalShipmentId == null
                && item.ProductOrderStore.ProductOrder.CancelRequestDate == null);
            var due = await active.AsNoTracking()
                .Where(item => (item.Status == ShipmentStatusEnum.AwaitingSellerConfirm && item.ReadyReminderSentAtUtc == null)
                    || (item.Status == ShipmentStatusEnum.Preparing && item.SellerConfirmedAtUtc != null && item.SlotStartUtc <= nowUtc
                        && (item.FailureReason == null || !item.FailureReason.StartsWith(ShipmentLifecycleRules.ScheduledCourierDispatchPrefix))))
                .OrderBy(item => item.SlotStartUtc)
                .Select(item => new { Shipment = item, item.ProductOrderStore.StoreId, item.ProductOrderStore.ProductOrder.OrderCode })
                .ToListAsync(cancellationToken);

            foreach (var row in due)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var shipment = row.Shipment;
                var deadline = ScheduledCourierDeadline(shipment);
                if (!deadline.HasValue || nowUtc >= deadline.Value)
                    continue;

                try
                {
                    if (shipment.Status == ShipmentStatusEnum.Preparing)
                    {
                        await DispatchCourierAsync(row.StoreId, shipment.ProductOrderStoreId, scheduled: true, cancellationToken);
                        continue;
                    }

                    var claimed = await active.Where(item => item.Id == shipment.Id && item.Status == ShipmentStatusEnum.AwaitingSellerConfirm
                            && item.ReadyReminderSentAtUtc == null && (item.ReadyDeadlineUtc ?? deadline.Value) > nowUtc)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ReadyReminderSentAtUtc, nowUtc), cancellationToken);
                    if (claimed == 0)
                        continue;

                    await PushToStoreUsersAsync(row.StoreId, PushTypeEnum.PushShipmentReadyNow,
                        row.OrderCode, TehranHm(deadline.Value), string.Empty);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "Scheduled courier action failed for shipment {ShipmentId}.", shipment.Id);
                }
            }
        }

        // job: ۳۰ دقیقه بعد از پرداخت اگر فروشنده هنوز اقدام نکرده یک‌بار پوش به ادمین‌ها («فروشنده X هنوز سفارش Y را آماده نکرده»)؛
        // ۱۵ دقیقه مانده به مهلت یک‌بار یادآوری به خود فروشنده؛ بعد از مهلت، مرسوله Failed می‌شود و سفارش با «درخواست لغو»
        // وارد صف ادمین می‌شود (استرداد پول همان جریان فعلی لغو سفارش است) و به مشتری پوش می‌رسد.
        public async Task<int> ProcessUnconfirmedAsync(CancellationToken cancellationToken = default)
        {
            var nowUtc = DateTime.UtcNow;
            List<long> adminIds = null;
            var shipments = await ActiveSellerShipments
                .Include(item => item.ProductOrderStore).ThenInclude(item => item.ProductOrder)
                .Include(item => item.ProductOrderStore).ThenInclude(item => item.Store)
                .Where(item => item.Status == ShipmentStatusEnum.AwaitingSellerConfirm
                               && (item.SellerConfirmDeadlineUtc != null ||
                                   (item.Provider == ShippingProviderEnum.Miare && !item.IsExpress && item.SlotEndUtc != null)))
                .AsTracking()
                .ToListAsync(cancellationToken);

            var hoursByStore = await LoadStoreHoursAsync(
                shipments.Select(item => item.ProductOrderStore.StoreId).Distinct().ToList(), cancellationToken);
            var expired = 0;
            foreach (var shipment in shipments)
            {
                var scheduledDeadline = ScheduledCourierDeadline(shipment);
                var deadline = (scheduledDeadline ?? shipment.SellerConfirmDeadlineUtc).Value;
                var orderStore = shipment.ProductOrderStore;
                var productOrder = orderStore.ProductOrder;
                try
                {
                    if (nowUtc >= deadline)
                    {
                        await using var expiryTransaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
                        await _context.Entry(shipment).ReloadAsync(cancellationToken);
                        await _context.Entry(productOrder).ReloadAsync(cancellationToken);
                        var refreshedDeadline = ScheduledCourierDeadline(shipment) ?? shipment.SellerConfirmDeadlineUtc;
                        if (shipment.Status != ShipmentStatusEnum.AwaitingSellerConfirm || productOrder.CancelledDate != null
                            || !refreshedDeadline.HasValue || refreshedDeadline.Value > nowUtc)
                            continue;
                        shipment.Status = ShipmentStatusEnum.Failed;
                        shipment.FailureReason = "SellerConfirmExpired";
                        if (productOrder.CancelRequestDate == null)
                        {
                            productOrder.CancelRequestDate = DateTime.Now;
                            if (string.IsNullOrWhiteSpace(productOrder.AdminDescription))
                                productOrder.AdminDescription = Resource.Notification.ShipmentSellerConfirmExpiredNote;
                        }
                        await _context.SaveChangesAsync(cancellationToken);
                        await expiryTransaction.CommitAsync(cancellationToken);
                        await _pushService.SendPushAsync(PushTypeEnum.PushShipmentSellerExpiredUser, productOrder.UserId,
                            token1: productOrder.OrderCode);
                        expired++;
                    }
                    else
                    {
                        // بازه‌ای: «۳۰ دقیقه بی‌اقدامی» فقط از ساعت کاری فروشگاه حساب می‌شود (هشدار نیمه‌شب به ادمین فایده ندارد)
                        var alertBase = shipment.CreatedAtUtc;
                        if (!shipment.IsExpress && _options.SellerNotReadyAdminAlertMinutes > 0
                            && hoursByStore.TryGetValue(orderStore.StoreId, out var storeHours))
                            alertBase = ShippingSlotRules.AddWorkingMinutes(shipment.CreatedAtUtc, _options.SellerNotReadyAdminAlertMinutes, storeHours)
                                .AddMinutes(-_options.SellerNotReadyAdminAlertMinutes);
                        if (ShipmentLifecycleRules.ShouldAlertSellerNotReady(alertBase, deadline,
                                shipment.SellerNotReadyAdminNotifiedAtUtc, nowUtc, _options.SellerNotReadyAdminAlertMinutes))
                        {
                            // ابتدا علامت و ذخیره (مثل هشدار تأخیر)، بعد پوش: شکست پوش باعث تکرار هر ۵ دقیقه نمی‌شود
                            shipment.SellerNotReadyAdminNotifiedAtUtc = nowUtc;
                            await _context.SaveChangesAsync(cancellationToken);
                            adminIds ??= await GetAdminUserIdsAsync(cancellationToken);
                            var storeName = string.IsNullOrWhiteSpace(orderStore.Store?.Name) ? $"#{orderStore.StoreId}" : orderStore.Store.Name.Trim();
                            foreach (var adminId in adminIds)
                                await PushToUserAsync(PushTypeEnum.PushShipmentSellerNotReadyAdmin, adminId,
                                    productOrder.OrderCode, storeName, TehranHm(deadline));
                        }
                        if (!scheduledDeadline.HasValue && shipment.SellerReminderSentAtUtc == null && deadline - nowUtc <= TimeSpan.FromMinutes(15))
                        {
                            shipment.SellerReminderSentAtUtc = nowUtc;
                            await _context.SaveChangesAsync(cancellationToken);
                            await PushToStoreUsersAsync(orderStore.StoreId, PushTypeEnum.PushShipmentSellerReminder,
                                productOrder.OrderCode, TehranHm(deadline), string.Empty);
                            // یادآوری پیامکی: سفارش هنوز بی‌پاسخ است و تا مهلت زمان کمی مانده (اولین یادآوری، برای سفارش بازه‌ای و اکسپرس)
                            await SendStoreSmsAsync(MessageTypeEnum.ProductOrderSellerReminderStore, orderStore.StoreId,
                                productOrder.OrderCode, ShipmentLifecycleRules.DeadlineText(deadline, nowUtc));
                        }
                    }
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "Processing unconfirmed shipment {ShipmentId} failed.", shipment.Id);
                }
            }
            expired += await ProcessPreparingAsync(nowUtc, cancellationToken);
            await NotifyLateShipmentsAsync(nowUtc, cancellationToken);
            await AskReceivedAsync(nowUtc, cancellationToken);
            return expired;
        }

        // پس از پایان مهلت، مرسوله‌ای که هنوز سفر ندارد وارد صف بررسی ادمین می‌شود.
        private async Task<int> ProcessPreparingAsync(DateTime nowUtc, CancellationToken cancellationToken)
        {
            var preparing = await ActiveSellerShipments
                .Include(item => item.ProductOrderStore).ThenInclude(item => item.ProductOrder)
                .Where(item => item.Status == ShipmentStatusEnum.Preparing
                    && (item.ReadyDeadlineUtc != null || (item.Provider == ShippingProviderEnum.Miare && !item.IsExpress && item.SlotEndUtc != null))
                    && item.FailureReason != ShipmentLifecycleRules.ScheduledCourierDispatchPending)
                .AsTracking()
                .ToListAsync(cancellationToken);
            var expired = 0;
            foreach (var shipment in preparing)
            {
                var deadline = ScheduledCourierDeadline(shipment) ?? shipment.ReadyDeadlineUtc;
                if (!deadline.HasValue || nowUtc < deadline.Value)
                    continue;
                var order = shipment.ProductOrderStore.ProductOrder;
                try
                {
                    await using var expiryTransaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
                    await _context.Entry(shipment).ReloadAsync(cancellationToken);
                    await _context.Entry(order).ReloadAsync(cancellationToken);
                    var refreshedDeadline = ScheduledCourierDeadline(shipment) ?? shipment.ReadyDeadlineUtc;
                    if (shipment.Status != ShipmentStatusEnum.Preparing || order.CancelledDate != null
                        || shipment.FailureReason == ShipmentLifecycleRules.ScheduledCourierDispatchPending
                        || !refreshedDeadline.HasValue || refreshedDeadline.Value > nowUtc)
                        continue;
                    shipment.Status = ShipmentStatusEnum.Failed;
                    var isScheduled = ScheduledCourierDeadline(shipment).HasValue;
                    shipment.FailureReason ??= isScheduled ? "ScheduledCourierWindowExpired" : "SellerNotReady";
                    await _context.SaveChangesAsync(cancellationToken);
                    await RequestOrderCancelReviewAsync(order, isScheduled ? Resource.Notification.ShipmentCourierFailedNote
                        : Resource.Notification.ShipmentNotReadyExpiredNote, cancellationToken);
                    await expiryTransaction.CommitAsync(cancellationToken);
                    await PushToUserAsync(PushTypeEnum.PushShipmentDelayedUser, order.UserId, order.OrderCode);
                    expired++;
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "Processing preparing shipment {ShipmentId} failed.", shipment.Id);
                }
            }
            return expired;
        }

        // سفارشی که پایان بازه‌ی تحویلش گذشته و هنوز تحویل نشده: یک‌بار پوش تأخیر به ادمین (به مشتری جداگانه «آیا تحویل گرفتید؟» می‌رود)
        private async Task NotifyLateShipmentsAsync(DateTime nowUtc, CancellationToken cancellationToken)
        {
            var activeStatuses = new[] { ShipmentStatusEnum.Requested, ShipmentStatusEnum.Accepted, ShipmentStatusEnum.PickedUp };
            var late = await _context.Shipments
                .Include(item => item.ProductOrderStore).ThenInclude(item => item.ProductOrder)
                .Where(item => activeStatuses.Contains(item.Status)
                               && item.SlotEndUtc != null && item.SlotEndUtc < nowUtc
                               && item.LateNotifiedAtUtc == null)
                .OrderBy(item => item.SlotEndUtc)
                .Take(100)
                .AsTracking()
                .ToListAsync(cancellationToken);
            if (late.Count == 0)
                return;
            var adminIds = await GetAdminUserIdsAsync(cancellationToken);
            foreach (var shipment in late)
            {
                try
                {
                    shipment.LateNotifiedAtUtc = nowUtc;
                    await _context.SaveChangesAsync(cancellationToken);
                    var order = shipment.ProductOrderStore.ProductOrder;
                    foreach (var adminId in adminIds)
                        await PushToUserAsync(PushTypeEnum.PushShipmentLateAdmin, adminId, order.OrderCode);
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "Late shipment notification failed for shipment {ShipmentId}.", shipment.Id);
                }
            }
        }

        // راس پایان بازه‌ی تحویل (مثلاً ساعت ۱۳ برای بازه‌ی ۹ تا ۱۳): پوش «آیا سفارش ... را تحویل گرفتید؟» با دکمه‌های بله/خیر.
        // یک‌بار برای هر سفارش (claim اتمی)، فقط اگر مشتری هنوز پاسخ نداده و سفارش لغو نشده. پاسخ مشتری تنها راه نهایی‌شدن تحویل است.
        private async Task AskReceivedAsync(DateTime nowUtc, CancellationToken cancellationToken)
        {
            var counted = new[]
            {
                ShipmentStatusEnum.AwaitingSellerConfirm, ShipmentStatusEnum.Preparing, ShipmentStatusEnum.Requested,
                ShipmentStatusEnum.Accepted, ShipmentStatusEnum.PickedUp, ShipmentStatusEnum.Delivered
            };
            var ids = await GetStatusIdsAsync(cancellationToken);
            var orderIds = await _context.Shipments.AsNoTracking()
                .Where(item => item.Provider == ShippingProviderEnum.Miare
                               && counted.Contains(item.Status)
                               && item.SlotEndUtc != null && item.SlotEndUtc <= nowUtc
                               && item.ProductOrderStore.ProductOrder.IsPaid
                               && item.ProductOrderStore.ProductOrder.UserReceived == null
                               && item.ProductOrderStore.ProductOrder.ReceiptAskedAtUtc == null
                               && item.ProductOrderStore.ProductOrder.ProductOrderStateId != ids.Canceled)
                .Select(item => item.ProductOrderStore.ProductOrderId)
                .Distinct()
                .Take(100)
                .ToListAsync(cancellationToken);

            foreach (var orderId in orderIds)
            {
                try
                {
                    var ends = await _context.Shipments.AsNoTracking()
                        .Where(item => item.ProductOrderStore.ProductOrderId == orderId && counted.Contains(item.Status))
                        .Select(item => item.SlotEndUtc)
                        .ToListAsync(cancellationToken);
                    if (!ShipmentLifecycleRules.ShouldAskReceived(ends, nowUtc))
                        continue;

                    var claimed = await _context.ProductOrders
                        .Where(order => order.Id == orderId && order.ReceiptAskedAtUtc == null && order.UserReceived == null)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(order => order.ReceiptAskedAtUtc, (DateTime?)nowUtc), cancellationToken);
                    if (claimed == 0)
                        continue;

                    var order = await _context.ProductOrders.AsNoTracking()
                        .Where(item => item.Id == orderId)
                        .Select(item => new { item.UserId, item.OrderCode })
                        .FirstOrDefaultAsync(cancellationToken);
                    if (order != null)
                        await PushToUserAsync(PushTypeEnum.PushOrderAskReceived, order.UserId, order.OrderCode);
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "Asking received for order {OrderId} failed.", orderId);
                }
            }
        }

        private Task<List<long>> GetAdminUserIdsAsync(CancellationToken cancellationToken) =>
            _context.Users.AsNoTracking()
                .Where(user => user.RoleId == (long)RoleEnum.Admin && !user.Deleted && !user.Locked)
                .Select(user => user.Id)
                .ToListAsync(cancellationToken);

        private async Task PushToUserAsync(PushTypeEnum type, long userId, string token1, string token2 = null, string token3 = null)
        {
            try { await _pushService.SendPushAsync(type, userId, token1: token1, token2: token2, token3: token3); }
            catch (Exception exception) { _logger.LogWarning(exception, "Shipment push {Type} failed for user {UserId}.", type, userId); }
        }

        // مشتری «تحویل نگرفتم» زد: فقط علامت می‌خورد که گزارش شده (پوش و پیامک ادمین را ProductOrderService می‌فرستد)
        public async Task ReportNotReceivedAsync(string productOrderId, CancellationToken cancellationToken = default)
        {
            var nowUtc = DateTime.UtcNow;
            var shipments = await _context.Shipments
                .Where(item => item.ProductOrderStore.ProductOrderId == productOrderId
                               && item.Provider == ShippingProviderEnum.Miare
                               && item.DisputeReportedAtUtc == null)
                .AsTracking()
                .ToListAsync(cancellationToken);
            foreach (var shipment in shipments)
                shipment.DisputeReportedAtUtc = nowUtc;
            if (shipments.Count > 0)
                await _context.SaveChangesAsync(cancellationToken);
        }

        public Task<BaseResultDto> CancelTipaxBeforeRefundAsync(string orderId, bool seller, CancellationToken cancellationToken) =>
            _tipax.CancelBeforeRefundAsync(orderId, seller, cancellationToken);

        public async Task CancelForOrderAsync(
            string productOrderId,
            CancellationToken cancellationToken = default)
        {
            var terminalStatuses = new[]
            {
                ShipmentStatusEnum.Delivered,
                ShipmentStatusEnum.Cancelled,
                ShipmentStatusEnum.Failed
            };

            var shipments = await _context.Shipments
                .Include(item => item.ProductOrderStore)
                .Where(item => item.ProductOrderStore.ProductOrderId == productOrderId &&
                               !terminalStatuses.Contains(item.Status))
                .AsTracking()
                .ToListAsync(cancellationToken);

            foreach (var shipment in shipments)
            {
                if (shipment.Provider == ShippingProviderEnum.Tipax)
                {
                    await _tipax.CancelAsync(shipment.Id, cancellationToken);
                    continue;
                }
                if (!_providers.TryGetValue(shipment.Provider, out var provider) ||
                    string.IsNullOrWhiteSpace(shipment.ExternalShipmentId))
                {
                    shipment.Status = ShipmentStatusEnum.Cancelled;
                    continue;
                }

                try
                {
                    var result = await provider.CancelShipmentAsync(new ShippingProviderCancelRequest
                    {
                        Provider = shipment.Provider,
                        ExternalShipmentId = shipment.ExternalShipmentId
                    }, cancellationToken);

                    if (result.IsSuccess)
                        shipment.Status = ShipmentStatusEnum.Cancelled;
                    else
                        shipment.FailureReason = result.ErrorMessage;
                }
                catch (Exception exception)
                {
                    shipment.FailureReason = exception.Message.Length > 1000
                        ? exception.Message[..1000]
                        : exception.Message;
                }
            }

            if (shipments.Count > 0)
                await _context.SaveChangesAsync(cancellationToken);
        }

        public async Task<int> ReconcileMiareTripsAsync(CancellationToken cancellationToken = default)
        {
            if (_options.TestMode || !_providers.TryGetValue(ShippingProviderEnum.Miare, out var provider)
                || provider is not MiareShippingProvider miare)
                return 0;

            var sinceUtc = DateTime.UtcNow.AddDays(-14);
            var ids = await _context.Shipments.AsNoTracking()
                .Where(item => item.Provider == ShippingProviderEnum.Miare
                    && item.ExternalShipmentId != null
                    && item.CreatedAtUtc >= sinceUtc
                    && (item.Status == ShipmentStatusEnum.Requested || item.Status == ShipmentStatusEnum.Accepted
                        || item.Status == ShipmentStatusEnum.PickedUp))
                .OrderBy(item => item.CreatedAtUtc)
                .Take(50)
                .Select(item => item.ExternalShipmentId)
                .ToListAsync(cancellationToken);

            var processed = 0;
            foreach (var id in ids)
            {
                try
                {
                    var snapshot = await miare.GetTripSnapshotAsync(id, cancellationToken);
                    if (snapshot == null)
                        continue;
                    await HandleMiareWebhookAsync(snapshot, cancellationToken);
                    processed++;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "Miare trip reconciliation failed for {TripId}.", id);
                }
            }
            return processed;
        }

        public async Task HandleMiareWebhookAsync(
            string payload,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(payload))
                return;

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(payload);
            }
            catch (JsonException exception)
            {
                _logger.LogWarning(exception, "Miare webhook payload was not valid JSON.");
                return;
            }

            using (doc)
            {
                var root = doc.RootElement;
                if (!MiareWebhookRules.TryReadTrip(root, out var tripId, out var normalizedState, out var trip))
                {
                    _logger.LogWarning("Miare webhook ignored: missing trip id or state (event: {Event}).",
                        root.ValueKind == JsonValueKind.Object && root.TryGetProperty("event", out var eventProp) ? eventProp.ToString() : null);
                    return;
                }

                var shipment = await _context.Shipments
                    .Include(item => item.ProductOrderStore).ThenInclude(item => item.ProductOrder).ThenInclude(item => item.User)
                    .Include(item => item.ProductOrderStore).ThenInclude(item => item.Store)
                    .AsTracking()
                    .FirstOrDefaultAsync(
                        item => item.ExternalShipmentId == tripId && item.Provider == ShippingProviderEnum.Miare,
                        cancellationToken);
                if (shipment == null)
                {
                    _logger.LogWarning("Miare webhook received for unknown trip {TripId}.", tripId);
                    return;
                }

                _logger.LogInformation("Miare webhook: trip {TripId} state '{State}' for shipment {ShipmentId} (currently {Status}).",
                    tripId, normalizedState, shipment.Id, shipment.Status);
                try
                {
                    await ApplyMiareStateAsync(shipment, normalizedState, trip, cancellationToken);
                }
                finally
                {
                    // اطلاعات پیک و تاریخچه بعد از منطق وضعیت ذخیره می‌شود و هیچ‌وقت آن را خراب نمی‌کند
                    await RecordMiareEventAsync(shipment, root, normalizedState, payload, cancellationToken);
                }
            }
        }

        // آخرین اطلاعات پیک (نام/تلفن/موقعیت) را روی مرسوله می‌نشاند و رویداد را برای نمایش «مراحل» و عیب‌یابی ذخیره می‌کند.
        // خطای ثبت تاریخچه فقط لاگ می‌شود؛ وضعیت مرسوله پیش‌تر ذخیره شده است.
        private async Task RecordMiareEventAsync(Shipment shipment, JsonElement root, string state, string payload, CancellationToken cancellationToken)
        {
            ShipmentEvent pending = null;
            try
            {
                var nowUtc = DateTime.UtcNow;
                var info = ShipmentCourierRules.Extract(root);
                ShipmentCourierRules.ApplyCourier(shipment, info, nowUtc);
                shipment.LastMiareState = state.Length > 60 ? state[..60] : state;
                shipment.LastMiareEventAtUtc = nowUtc;

                var hash = ShipmentCourierRules.HashPayload(payload);
                var last = await _context.ShipmentEvents.AsNoTracking()
                    .Where(item => item.ShipmentId == shipment.Id)
                    .OrderByDescending(item => item.Id)
                    .Select(item => new { item.State, item.ReceivedAtUtc, item.PayloadHash })
                    .FirstOrDefaultAsync(cancellationToken);
                var count = last == null
                    ? 0
                    : await _context.ShipmentEvents.CountAsync(item => item.ShipmentId == shipment.Id, cancellationToken);

                if (ShipmentCourierRules.ShouldStoreEvent(last?.State, last?.ReceivedAtUtc, last?.PayloadHash, state, hash, nowUtc, count))
                {
                    pending = new ShipmentEvent
                    {
                        ShipmentId = shipment.Id,
                        State = state.Length > 60 ? state[..60] : state,
                        ReceivedAtUtc = nowUtc,
                        CourierName = info.Name,
                        Latitude = info.Latitude,
                        Longitude = info.Longitude,
                        PayloadHash = hash,
                        PayloadJson = ShipmentCourierRules.SanitizePayload(payload)
                    };
                    _context.ShipmentEvents.Add(pending);
                }
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception)
            {
                if (pending != null)
                    _context.Entry(pending).State = EntityState.Detached; // وگرنه SaveChanges بعدی همین خطا را دوباره می‌دهد
                _logger.LogWarning(exception, "Recording Miare courier info for shipment {ShipmentId} failed.", shipment.Id);
            }
        }

        // یک وضعیت میاره را فقط رو به جلو اعمال می‌کند (وب‌هوک تکراری/جابه‌جا بی‌اثر است) و اثرهای جانبی را یک‌بار انجام می‌دهد.
        private async Task ApplyMiareStateAsync(Shipment shipment, string state, JsonElement root, CancellationToken cancellationToken)
        {
            var nowUtc = DateTime.UtcNow;
            // A repeated final event may supply/correct the cost without repeating lifecycle side effects.
            if (state == "delivered" &&
                MiareAmountRules.TryReadProviderCostRial(root, _options.Miare.AmountUnit, out var providerCost) &&
                shipment.ProviderCost != providerCost)
            {
                shipment.ProviderCost = providerCost;
                await _context.SaveChangesAsync(cancellationToken);
            }
            switch (state)
            {
                case "assign_queue":
                    await AdvanceAsync(shipment, ShipmentStatusEnum.Requested, cancellationToken);
                    break;
                case "pickup":
                    await AdvanceAsync(shipment, ShipmentStatusEnum.Accepted, cancellationToken);
                    break;
                case "dropoff": // پیک کالا را از فروشگاه گرفته و حرکت کرده
                    if (await AdvanceAsync(shipment, ShipmentStatusEnum.PickedUp, cancellationToken))
                        await OnPickedUpAsync(shipment, cancellationToken);
                    break;
                case "delivered":
                    if (!ShipmentLifecycleRules.CanAdvance(shipment.Status, ShipmentStatusEnum.Delivered))
                        break;
                    shipment.Status = ShipmentStatusEnum.Delivered;
                    shipment.DeliveredAtUtc = nowUtc;
                    var missedPickup = shipment.ShippedNotifiedAtUtc == null;
                    shipment.ShippedNotifiedAtUtc ??= nowUtc; // پس از تحویل، پیام «در راه است» دیگر نباید ارسال شود
                    await _context.SaveChangesAsync(cancellationToken);
                    if (missedPickup)
                    {
                        try
                        {
                            await MarkOrderSentAsync(shipment.ProductOrderStore.ProductOrder.Id, cancellationToken);
                        }
                        catch (Exception exception)
                        {
                            _logger.LogWarning(exception, "Marking delivered order {OrderId} as sent failed.", shipment.ProductOrderStore.ProductOrder.Id);
                        }
                    }
                    await OnDeliveredAsync(shipment, cancellationToken);
                    break;
                case "returning": // مشتری تحویل نگرفت/پیک نتوانست تحویل بدهد و کالا برمی‌گردد
                    if (!ShipmentLifecycleRules.CanAdvance(shipment.Status, ShipmentStatusEnum.Failed))
                        break;
                    shipment.Status = ShipmentStatusEnum.Failed;
                    shipment.FailureReason = "Returning";
                    await _context.SaveChangesAsync(cancellationToken);
                    await RequestOrderCancelReviewAsync(shipment.ProductOrderStore.ProductOrder, Resource.Notification.ShipmentReturningNote, cancellationToken);
                    await PushToStoreUsersAsync(shipment.ProductOrderStore.StoreId, PushTypeEnum.PushShipmentReturning,
                        shipment.ProductOrderStore.ProductOrder.OrderCode, string.Empty, string.Empty);
                    break;
                case "canceled_by_delay":
                case "canceled_by_miare":
                    await OnCourierCanceledAsync(shipment, state, cancellationToken);
                    break;
                case "canceled_by_client":
                    if (ShipmentLifecycleRules.CanAdvance(shipment.Status, ShipmentStatusEnum.Cancelled))
                    {
                        shipment.Status = ShipmentStatusEnum.Cancelled;
                        shipment.FailureReason = "Miare state: " + state;
                        await _context.SaveChangesAsync(cancellationToken);
                    }
                    break;
            }
        }

        private async Task<bool> AdvanceAsync(Shipment shipment, ShipmentStatusEnum next, CancellationToken cancellationToken)
        {
            if (!ShipmentLifecycleRules.CanAdvance(shipment.Status, next))
                return false;
            shipment.Status = next;
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }

        // ارسال با میاره = لحظه‌ای که پیک واقعاً کالا را گرفته. یک‌بار: وضعیت سفارش «ارسال»، پیامک و پوش کد تحویل به مشتری.
        private async Task OnPickedUpAsync(Shipment shipment, CancellationToken cancellationToken)
        {
            if (shipment.ShippedNotifiedAtUtc != null)
                return;
            shipment.ShippedNotifiedAtUtc = DateTime.UtcNow; // اول «claim» می‌شود تا وب‌هوک تکراری دوبار پیام نفرستد
            await _context.SaveChangesAsync(cancellationToken);

            var orderStore = shipment.ProductOrderStore;
            var order = orderStore.ProductOrder;
            try
            {
                await MarkOrderSentAsync(order.Id, cancellationToken);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Marking order {OrderId} as sent failed.", order.Id);
            }

            var slotText = string.Empty;
            if (shipment.IsExpress)
                slotText = ShippingExpressRules.DeliveryText(_options.Express.DeliveryMinHours, _options.Express.DeliveryMaxHours);
            else if (shipment.SlotStartUtc.HasValue && shipment.SlotEndUtc.HasValue)
                slotText = string.Format(Resource.Notification.ShipmentSlotRangeFormat,
                    ShipmentLifecycleRules.FormatHour(ShippingSlotRules.ToTehran(shipment.SlotStartUtc.Value).TimeOfDay),
                    ShipmentLifecycleRules.FormatHour(ShippingSlotRules.ToTehran(shipment.SlotEndUtc.Value).TimeOfDay));
            try
            {
                // قالب کاوه‌نگار: %token = نام، %token2 = شماره سفارش (متن و لینک)، %token3 = کد تحویل، %token10 = فروشگاه، %token20 = بازه
                await _messageSender.SendMessageAsync(
                    messageType: MessageTypeEnum.ProductOrderShippedMiare,
                    mobileReceptor: order.User?.Mobile,
                    emailReceptor: null,
                    token1: Application.Services.Order.CartSrv.AbandonedCartReminderRules.FirstNameOnly(order.User?.FirstName) ?? Resource.Notification.AbandonedCartDefaultCustomerName,
                    token2: order.OrderCode,
                    token3: shipment.DeliveryCode,
                    token4: ShipmentLifecycleRules.ForSmsToken(orderStore.Store?.Name),
                    token5: ShipmentLifecycleRules.ForSmsToken(slotText));
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Shipped SMS failed for order {OrderId}.", order.Id);
            }
            await PushToUserAsync(PushTypeEnum.PushShipmentShippedUser, order.UserId, shipment.DeliveryCode, order.OrderCode);
        }

        private async Task MarkOrderSentAsync(string orderId, CancellationToken cancellationToken)
        {
            var ids = await GetStatusIdsAsync(cancellationToken);
            var now = DateTime.Now;
            // فقط از «ثبت‌شده/در حال پردازش»؛ سفارش «تحویل شده» به عقب برنمی‌گردد
            await _context.ProductOrders
                .Where(order => order.Id == orderId
                                && !order.ProductOrderStores.Any(os => !os.Deleted && os.ShippingProvider == ShippingProviderEnum.Tipax &&
                                    (os.Shipment == null || (os.Shipment.Status != ShipmentStatusEnum.PickedUp && os.Shipment.Status != ShipmentStatusEnum.Delivered)))
                                && (order.ProductOrderStatusId == ids.Insert || order.ProductOrderStatusId == ids.Process))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(order => order.ProductOrderStatusId, ids.Send)
                    .SetProperty(order => order.SentDate, (DateTime?)now), cancellationToken);
        }

        private async Task<(long Insert, long Process, long Send, long Delivered, long Canceled)> GetStatusIdsAsync(CancellationToken cancellationToken)
        {
            var labels = new[]
            {
                ProductOrderStatusEnum.ProductOrderStatus_Insert.ToString(),
                ProductOrderStatusEnum.ProductOrderStatus_Proccess.ToString(),
                ProductOrderStatusEnum.ProductOrderStatus_Send.ToString(),
                ProductOrderStatusEnum.ProductOrderStatus_Delivered.ToString(),
                ProductOrderStateEnum.ProductOrderState_Canceled.ToString()
            };
            var map = await _context.Codes.AsNoTracking()
                .Where(code => labels.Contains(code.Label))
                .ToDictionaryAsync(code => code.Label, code => code.Id, cancellationToken);
            return (map.GetValueOrDefault(labels[0]), map.GetValueOrDefault(labels[1]), map.GetValueOrDefault(labels[2]),
                map.GetValueOrDefault(labels[3]), map.GetValueOrDefault(labels[4]));
        }

        // پیک کد تحویل را از مشتری گرفته و میاره تحویل را ثبت کرده: مرسوله «تحویل شد» است، ولی سفارش را فقط خود مشتری نهایی می‌کند
        // (پوش راس پایان بازه: «آیا تحویل گرفتید؟»؛ AskReceivedAsync). اگر پایان بازه گذشته باشد، job بعدی (≤ ۵ دقیقه) همان پوش را می‌فرستد.
        private Task OnDeliveredAsync(Shipment shipment, CancellationToken cancellationToken) => Task.CompletedTask;

        // پیک بعد از ۲۰ دقیقه تأخیر (یا توسط پشتیبانی میاره) لغو شد: اگر هنوز وقت مفید مانده، یک‌بار دیگر از فروشنده تأیید
        // می‌گیریم؛ وگرنه شکست و سفارش وارد صف بررسی/استرداد ادمین می‌شود.
        private async Task OnCourierCanceledAsync(Shipment shipment, string state, CancellationToken cancellationToken)
        {
            if (!ShipmentLifecycleRules.CanAdvance(shipment.Status, ShipmentStatusEnum.Cancelled))
                return;
            var nowUtc = DateTime.UtcNow;
            var orderStore = shipment.ProductOrderStore;
            var order = orderStore.ProductOrder;
            var preParcel = shipment.Status is ShipmentStatusEnum.Requested or ShipmentStatusEnum.Accepted;

            if (preParcel && ShipmentLifecycleRules.MayRetryCourier(shipment.CourierRetryCount, shipment.SlotEndUtc, nowUtc,
                    _options.MinDeliveryMinutes, _options.SellerConfirmMinutes))
            {
                var deadline = ShippingSlotRules.ReadyDeadline(shipment.SlotEndUtc.Value, _options.MinDeliveryMinutes);
                shipment.Status = ShipmentStatusEnum.Preparing;
                shipment.CourierRetryCount++;
                shipment.FailureReason = Truncate($"{Resource.Notification.ShipmentCourierCanceledNote} ({state}, trip {shipment.ExternalShipmentId})");
                shipment.ExternalShipmentId = null;
                shipment.TrackingCode = null;
                shipment.RequestedAtUtc = null;
                shipment.ReadyAtUtc = null;
                shipment.PickupDeadlineUtc = null;
                shipment.ReadyReminderSentAtUtc = null;
                shipment.ReadyDeadlineUtc = deadline;
                await _context.SaveChangesAsync(cancellationToken);
                await PushToStoreUsersAsync(orderStore.StoreId, PushTypeEnum.PushShipmentCourierCanceled,
                    order.OrderCode, TehranHm(deadline), string.Empty);
                return;
            }

            shipment.Status = ShipmentStatusEnum.Failed;
            shipment.FailureReason = "Miare state: " + state;
            await _context.SaveChangesAsync(cancellationToken);
            await RequestOrderCancelReviewAsync(order, Resource.Notification.ShipmentCourierFailedNote, cancellationToken);
            await PushToUserAsync(PushTypeEnum.PushShipmentDelayedUser, order.UserId, order.OrderCode);
        }

        // سفارش را در صف «درخواست لغو» ادمین می‌گذارد (استرداد پول همان جریان فعلی لغو سفارش است)
        private async Task RequestOrderCancelReviewAsync(ProductOrder order, string note, CancellationToken cancellationToken)
        {
            var tracked = await _context.ProductOrders.AsTracking().FirstOrDefaultAsync(item => item.Id == order.Id, cancellationToken);
            if (tracked == null || tracked.CancelRequestDate != null)
                return;
            tracked.CancelRequestDate = DateTime.Now;
            if (string.IsNullOrWhiteSpace(tracked.AdminDescription))
                tracked.AdminDescription = note;
            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
