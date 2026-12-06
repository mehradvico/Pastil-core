using Application.Common.Dto.Result;
using Application.Services.Order.DeliverySrv;
using Application.Services.Order.DeliverySrv.iface;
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
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.ShippingSrv
{
    public class ShippingQuoteService : IShippingQuoteService
    {
        private readonly IDataBaseContext _context;
        private readonly IDeliveryService _deliveryService;
        private readonly IShippingSlotService _slotService;
        private readonly IStoreWorkingHourService _workingHourService;
        private readonly IReadOnlyDictionary<ShippingProviderEnum, IShippingProvider> _providers;
        private readonly ShippingOptions _options;
        private readonly ILogger<ShippingQuoteService> _logger;

        public ShippingQuoteService(
            IDataBaseContext context,
            IDeliveryService deliveryService,
            IShippingSlotService slotService,
            IStoreWorkingHourService workingHourService,
            IEnumerable<IShippingProvider> providers,
            IOptions<ShippingOptions> options,
            ILogger<ShippingQuoteService> logger)
        {
            _context = context;
            _deliveryService = deliveryService;
            _slotService = slotService;
            _workingHourService = workingHourService;
            _providers = providers.ToDictionary(item => item.Provider);
            _options = options.Value;
            _logger = logger;
        }

        public async Task<BaseResultDto<List<ShippingQuoteVDto>>> CreateQuotesAsync(
            long userId,
            long storeId,
            CancellationToken cancellationToken = default)
        {
            var cart = await _context.Carts
                .Include(item => item.Address).ThenInclude(item => item.City).ThenInclude(item => item.State)
                .Include(item => item.CartStores).ThenInclude(item => item.Store)
                    .ThenInclude(item => item.City).ThenInclude(item => item.State)
                .Include(item => item.CartStores)
                    .ThenInclude(item => item.CartItems)
                        .ThenInclude(item => item.ProductItem)
                            .ThenInclude(item => item.Product)
                .AsTracking()
                .FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
            var cartStore = cart?.CartStores.FirstOrDefault(item => item.StoreId == storeId && item.Active);
            if (cartStore == null || cartStore.CartItems == null || !cartStore.CartItems.Any())
                return Failed(Resource.Notification.ShippingActiveCartNotFoundForStore);
            if (!cart.AddressId.HasValue || cart.Address == null)
                return Failed(Resource.Notification.ShippingSelectDeliveryAddressFirst);

            var deliveries = await _context.Deliveries
                .Include(item => item.DeliveryType)
                .Include(item => item.DeliveryDistance)
                .AvailableForStore(cartStore, cart.Address)
                .OrderBy(item => item.Id)
                .ToListAsync(cancellationToken);
            if (deliveries.Count == 0)
            {
                var storeHasActiveMethods = await _context.Deliveries.AnyAsync(
                    item => item.StoreId == storeId && item.Active && !item.Deleted, cancellationToken);
                return Failed(storeHasActiveMethods
                    ? Resource.Notification.ShippingQuoteCurrentlyUnavailable
                    : Resource.Notification.ShippingNoActiveDeliveryMethodForStore);
            }

            var now = DateTime.UtcNow;
            var results = new List<ShippingQuoteVDto>();
            foreach (var delivery in deliveries)
            {
                if (delivery.ShippingProvider == ShippingProviderEnum.Tipax)
                {
                    if (delivery.LivePricing && delivery.DeliveryType?.Label == StoreShippingRules.TipaxLabel &&
                        _providers.TryGetValue(ShippingProviderEnum.Tipax, out var tipax))
                        await AddTipaxQuotesAsync(cart, cartStore, delivery, tipax, results, cancellationToken);
                    continue;
                }

                // میاره همیشه با برآورد زنده‌ی خودش قیمت می‌گیرد؛ اگر ردیف ارسال فروشگاه LivePricing=false باشد، قبلاً قیمت ثابت (BasePrice، معمولاً ۰) و «رایگان» می‌شد.
                if (delivery.ShippingProvider != ShippingProviderEnum.Miare && (!delivery.LivePricing || delivery.ShippingProvider == ShippingProviderEnum.None))
                {
                    var staticDelivery = _deliveryService.GetDelivery(cart, delivery, storeId);
                    if (staticDelivery == null)
                        continue;

                    if (delivery.AllowPrepaid && !delivery.AfterRent)
                        results.Add(await SaveQuoteAsync(cart, cartStore, delivery,
                            ShippingPaymentModeEnum.Prepaid, staticDelivery.DeliveryPrice, null, now, cancellationToken));
                    if (delivery.AllowReceiverPay || delivery.AfterRent)
                        results.Add(await SaveQuoteAsync(cart, cartStore, delivery,
                            ShippingPaymentModeEnum.ReceiverPays, staticDelivery.DeliveryPrice, null, now, cancellationToken));
                    continue;
                }

                if (cartStore.Store?.Location == null || cart.Address.Location == null)
                {
                    _logger.LogWarning(
                        "ShippingQuote: skipping live-priced Delivery {DeliveryId} ({Provider}) for Store {StoreId} - missing Location (Store.Location null: {StoreLocationNull}, Address.Location null: {AddressLocationNull}).",
                        delivery.Id, delivery.ShippingProvider, storeId,
                        cartStore.Store?.Location == null, cart.Address.Location == null);
                    continue;
                }
                if (!_providers.TryGetValue(delivery.ShippingProvider, out var provider))
                {
                    _logger.LogWarning(
                        "ShippingQuote: skipping live-priced Delivery {DeliveryId} - no IShippingProvider registered for {Provider}.",
                        delivery.Id, delivery.ShippingProvider);
                    continue;
                }

                // میاره: مقصد خارج از محدوده (مثلاً شهر دیگر) اصلاً استعلام نمی‌شود؛ area_coverage میاره فقط مبدأ را می‌سنجد
                var maxDistanceKm = GetMaxDistanceKm(delivery.ShippingProvider);
                if (maxDistanceKm > 0)
                {
                    var distanceKm = ShippingGeoRules.DistanceKm(
                        cartStore.Store.Location.Y, cartStore.Store.Location.X,
                        cart.Address.Location.Y, cart.Address.Location.X);
                    if (!ShippingGeoRules.IsWithinRange(distanceKm, maxDistanceKm))
                    {
                        _logger.LogInformation(
                            "ShippingQuote: {Provider} skipped for Delivery {DeliveryId}, Store {StoreId} - address is {Distance:F0} km away (limit {Limit} km).",
                            delivery.ShippingProvider, delivery.Id, storeId, distanceKm, maxDistanceKm);
                        continue;
                    }
                }

                var request = CreateProviderRequest(cart, cartStore, delivery.ShippingProvider);
                if (request == null) continue;
                var providerResult = await provider.GetQuoteAsync(request, cancellationToken);
                if (!providerResult.IsSuccess)
                {
                    _logger.LogWarning(
                        "ShippingQuote: {Provider} quote failed for Delivery {DeliveryId}, Store {StoreId} - {Error}",
                        delivery.ShippingProvider, delivery.Id, storeId, providerResult.ErrorMessage);
                    continue;
                }

                var freePastilCourier = PastilFreeDeliveryRules.Qualifies(cartStore.Price, cart.RebatePrice, delivery.ShippingProvider);
                if (delivery.AllowPrepaid || freePastilCourier)
                    results.Add(await SaveQuoteAsync(cart, cartStore, delivery,
                        ShippingPaymentModeEnum.Prepaid, providerResult.Price,
                        providerResult.ExternalQuoteId, now, cancellationToken));
                if (delivery.AllowReceiverPay && !freePastilCourier)
                    results.Add(await SaveQuoteAsync(cart, cartStore, delivery,
                        ShippingPaymentModeEnum.ReceiverPays, providerResult.Price,
                        providerResult.ExternalQuoteId, now, cancellationToken));

                // اکسپرس فقط میاره و پیش‌پرداخت است؛ در طرح ارسال رایگان، اضافه اکسپرس را هم پاستیل تأمین می‌کند.
                if (delivery.ShippingProvider == ShippingProviderEnum.Miare && (delivery.AllowPrepaid || freePastilCourier) &&
                    await IsExpressAvailableAsync(cartStore, cart, now, cancellationToken))
                {
                    var surcharge = await GetExpressSurchargeAsync(provider, cancellationToken);
                    results.Add(await SaveQuoteAsync(cart, cartStore, delivery,
                        ShippingPaymentModeEnum.Prepaid, ShippingExpressRules.ExpressPrice(providerResult.Price, surcharge),
                        providerResult.ExternalQuoteId, now, cancellationToken, isExpress: true, expressSurcharge: surcharge));
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
            return results.Any()
                ? new BaseResultDto<List<ShippingQuoteVDto>>(true, results)
                : Failed(Resource.Notification.ShippingQuoteCurrentlyUnavailable);
        }

        private async Task AddTipaxQuotesAsync(Cart cart, CartStore cartStore, Delivery delivery,
            IShippingProvider provider, List<ShippingQuoteVDto> results, CancellationToken cancellationToken)
        {
            var store = cartStore.Store;
            var address = cart.Address;
            if (!TipaxAddressesValid(store, address))
                return;

            var request = CreateProviderRequest(cart, cartStore, ShippingProviderEnum.Tipax);
            if (request == null) return;
            foreach (var mode in new[] { ShippingPaymentModeEnum.Prepaid, ShippingPaymentModeEnum.ReceiverPays })
            {
                if (!TipaxPaymentEnabled(delivery, mode))
                    continue;

                request.PaymentMode = mode;
                var rate = await provider.GetQuoteAsync(request, cancellationToken);
                if (!rate.IsSuccess || !double.IsFinite(rate.Price) || rate.Price <= 0 ||
                    string.IsNullOrWhiteSpace(rate.ExternalQuoteId) || rate.ExternalQuoteId.Length > 250)
                {
                    _logger.LogWarning("Tipax quote unavailable for store {StoreId}, delivery {DeliveryId}, payment {Mode}: {Reason}",
                        store.Id, delivery.Id, mode, rate.ErrorMessage);
                    continue;
                }

                var option = await SaveQuoteAsync(cart, cartStore, delivery, mode, rate.Price,
                    rate.ExternalQuoteId, DateTime.UtcNow, cancellationToken);
                option.ServiceTitle = rate.ServiceTitle;
                results.Add(option);
            }
        }

        private static bool TipaxAddressesValid(Store store, Address address) =>
            store != null && address != null &&
            TipaxShippingProvider.IsDispatchAddressValid(store.Name, TipaxShippingProvider.SenderMobile(store.Mobile, store.Phone), store.Address, null,
                store.Location?.Y, store.Location?.X, sender: true) &&
            TipaxShippingProvider.IsDispatchAddressValid($"{address.FirstName} {address.LastName}", address.Mobile,
                address.AddressValue, address.PostalCode, address.Location?.Y, address.Location?.X, sender: false);

        private static bool TipaxPaymentEnabled(Delivery delivery, ShippingPaymentModeEnum? mode) =>
            delivery.ShippingProvider == ShippingProviderEnum.Tipax && delivery.LivePricing &&
            ((mode == ShippingPaymentModeEnum.Prepaid && delivery.AllowPrepaid) ||
             (mode == ShippingPaymentModeEnum.ReceiverPays && delivery.AllowReceiverPay));

        public async Task<BaseResultDto> SelectQuoteAsync(
            long userId,
            Guid quoteToken,
            long? slotId = null,
            DateTime? slotDate = null,
            CancellationToken cancellationToken = default)
        {
            var quote = await _context.ShippingQuotes
                .Include(item => item.Address).ThenInclude(address => address.City)
                .Include(item => item.CartStore).ThenInclude(item => item.Store)
                .Include(item => item.CartStore)
                    .ThenInclude(item => item.Cart)
                .AsTracking()
                .FirstOrDefaultAsync(item => item.Token == quoteToken && item.UserId == userId, cancellationToken);
            if (quote == null)
                return new BaseResultDto(false, Resource.Notification.ShippingSelectedQuoteInvalid);
            if (quote.Status != ShippingQuoteStatusEnum.Active || quote.ExpiresAtUtc <= DateTime.UtcNow)
                return new BaseResultDto(false, Resource.Notification.ShippingQuoteExpiredRefetch);
            if (quote.CartStore?.Cart?.AddressId != quote.AddressId)
                return new BaseResultDto(false, Resource.Notification.ShippingCartAddressChangedRefetchQuote);
            if (quote.PaymentMode == ShippingPaymentModeEnum.ReceiverPays &&
                PastilFreeDeliveryRules.Qualifies(quote.CartStore.Price, quote.CartStore.Cart.RebatePrice, quote.Provider))
                return new BaseResultDto(false, Resource.Notification.ShippingQuoteExpiredFetchNew);

            var current = await _context.Deliveries.AsNoTracking().AvailableForStore(quote.CartStore, quote.Address)
                .FirstOrDefaultAsync(item => item.Id == quote.DeliveryId, cancellationToken);
            if (current == null || current.ShippingProvider != quote.Provider ||
                (quote.Provider == ShippingProviderEnum.Tipax && (!_options.Tipax.Enabled || !TipaxPaymentEnabled(current, quote.PaymentMode))))
                return new BaseResultDto(false, Resource.Notification.ShippingSelectedMethodNoLongerActive);
            if (quote.Provider == ShippingProviderEnum.Miare && quote.PaymentMode == ShippingPaymentModeEnum.Prepaid &&
                !current.AllowPrepaid && !PastilFreeDeliveryRules.Qualifies(quote.CartStore.Price, quote.CartStore.Cart.RebatePrice, quote.Provider))
                return new BaseResultDto(false, Resource.Notification.ShippingQuoteExpiredFetchNew);
            if (quote.Provider == ShippingProviderEnum.Tipax &&
                (!TipaxAddressesValid(quote.CartStore.Store, quote.Address) ||
                 !TipaxShippingProvider.MatchesQuotedCities(quote.ExternalQuoteId, quote.CartStore.Store.CityId, quote.Address.CityId)))
                return new BaseResultDto(false, Resource.Notification.ShippingCartAddressChangedRefetchQuote);

            // ارسال با میاره بدون روز و بازه‌ی معتبر انتخاب نمی‌شود؛ روش‌های دیگر (پست و ...) زمان‌بندی ندارند
            var requiresSlot = quote.Provider == ShippingProviderEnum.Miare && !quote.IsExpress;
            if (quote.IsExpress)
            {
                // اکسپرس بدون روز/بازه است؛ ولی فقط در ساعت کاری و برای فروشگاهِ فعال‌کننده پذیرفته می‌شود
                var expressStore = await _context.Stores.AsNoTracking()
                    .FirstOrDefaultAsync(item => item.Id == quote.CartStore.StoreId, cancellationToken);
                if (!ShippingExpressRules.IsOpen(DateTime.UtcNow, _options.Express.OpenTime, _options.Express.CloseTime) ||
                    !_options.Express.Enabled || expressStore?.ExpressShippingEnabled != true ||
                    !await _workingHourService.IsOpenAsync(expressStore.Id, DateTime.UtcNow, cancellationToken))
                    return new BaseResultDto(false, Resource.Notification.ShippingExpressNotAvailable);
            }
            if (requiresSlot)
            {
                if (!slotId.HasValue || !slotDate.HasValue)
                    return new BaseResultDto(false, Resource.Notification.ShippingSlotRequired);
                var slotValidation = await _slotService.ValidateSelectionAsync(quote.CartStore.StoreId, slotId.Value, slotDate.Value, cancellationToken);
                if (!slotValidation.IsSuccess)
                    return slotValidation;
            }

            var previousQuotes = await _context.ShippingQuotes.AsTracking()
                .Where(item => item.CartStoreId == quote.CartStoreId &&
                    item.Status == ShippingQuoteStatusEnum.Selected)
                .ToListAsync(cancellationToken);
            foreach (var previousQuote in previousQuotes)
                previousQuote.Status = ShippingQuoteStatusEnum.Cancelled;

            quote.Status = ShippingQuoteStatusEnum.Selected;
            quote.SelectedAtUtc = DateTime.UtcNow;
            quote.CartStore.DeliveryId = quote.DeliveryId;
            quote.CartStore.ShippingQuoteId = quote.Id;
            quote.CartStore.ShippingProvider = quote.Provider;
            quote.CartStore.ShippingPaymentMode = quote.PaymentMode;
            quote.CartStore.ShippingQuotedPrice = quote.Price;
            quote.CartStore.ShippingSlotId = requiresSlot ? slotId : null;
            quote.CartStore.ShippingSlotDate = requiresSlot ? slotDate?.Date : null;
            quote.CartStore.ShippingIsExpress = quote.IsExpress;
            quote.CartStore.DeliveryPrice = quote.PaymentMode == ShippingPaymentModeEnum.Prepaid
                ? quote.Price
                : 0;

            await _context.SaveChangesAsync(cancellationToken);
            return new BaseResultDto(true, Resource.Notification.ShippingMethodSelectedSuccessfully);
        }

        public async Task<BaseResultDto> ValidateSelectionAsync(
            CartStore cartStore,
            long userId,
            Address address,
            CancellationToken cancellationToken = default)
        {
            if (!cartStore.DeliveryId.HasValue)
                return new BaseResultDto(false, Resource.Notification.ShippingMethodNotSelected);

            var addressId = address?.Id;
            var delivery = await _context.Deliveries.AsNoTracking()
                .AvailableForStore(cartStore, address)
                .FirstOrDefaultAsync(item => item.Id == cartStore.DeliveryId.Value, cancellationToken);
            if (delivery == null)
                return new BaseResultDto(false, Resource.Notification.ShippingSelectedMethodNoLongerActive);
            if (delivery.ShippingProvider == ShippingProviderEnum.Miare && cartStore.ShippingPaymentMode == ShippingPaymentModeEnum.Prepaid &&
                !delivery.AllowPrepaid && !PastilFreeDeliveryRules.Qualifies(cartStore.Price, cartStore.Cart.RebatePrice, delivery.ShippingProvider))
                return new BaseResultDto(false, Resource.Notification.ShippingQuoteExpiredFetchNew);
            if (cartStore.ShippingProvider == ShippingProviderEnum.Tipax || delivery.ShippingProvider == ShippingProviderEnum.Tipax)
            {
                if (!_options.Tipax.Enabled || cartStore.ShippingProvider != ShippingProviderEnum.Tipax ||
                    !TipaxPaymentEnabled(delivery, cartStore.ShippingPaymentMode) || !TipaxAddressesValid(cartStore.Store, address))
                    return new BaseResultDto(false, Resource.Notification.ShippingLiveQuoteRequiredForMethod);
            }
            if (delivery.ShippingProvider != ShippingProviderEnum.Miare && (!delivery.LivePricing || delivery.ShippingProvider == ShippingProviderEnum.None))
                return new BaseResultDto(true);
            if (delivery.ShippingProvider == ShippingProviderEnum.Miare && cartStore.ShippingIsExpress)
            {
                // اکسپرس: بدون بازه؛ ولی هنوز باید فعال و در ساعت کاری باشد
                if (!_options.Express.Enabled || cartStore.Store?.ExpressShippingEnabled != true ||
                    !ShippingExpressRules.IsOpen(DateTime.UtcNow, _options.Express.OpenTime, _options.Express.CloseTime) ||
                    !await _workingHourService.IsOpenAsync(cartStore.StoreId, DateTime.UtcNow, cancellationToken))
                    return new BaseResultDto(false, Resource.Notification.ShippingExpressNotAvailable);
            }
            else if (delivery.ShippingProvider == ShippingProviderEnum.Miare)
            {
                if (!cartStore.ShippingSlotId.HasValue || !cartStore.ShippingSlotDate.HasValue)
                    return new BaseResultDto(false, Resource.Notification.ShippingSlotRequired);
                var slotValidation = await _slotService.ValidateSelectionAsync(
                    cartStore.StoreId, cartStore.ShippingSlotId.Value, cartStore.ShippingSlotDate.Value, cancellationToken);
                if (!slotValidation.IsSuccess)
                    return slotValidation;
            }
            if (!cartStore.ShippingQuoteId.HasValue || !addressId.HasValue)
                return new BaseResultDto(false, Resource.Notification.ShippingLiveQuoteRequiredForMethod);

            var quote = await _context.ShippingQuotes.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == cartStore.ShippingQuoteId.Value &&
                    item.UserId == userId && item.CartStoreId == cartStore.Id &&
                    item.AddressId == addressId.Value && item.DeliveryId == delivery.Id &&
                    item.Status == ShippingQuoteStatusEnum.Selected, cancellationToken);
            if (quote == null || quote.ExpiresAtUtc <= DateTime.UtcNow)
                return new BaseResultDto(false, Resource.Notification.ShippingQuoteExpiredFetchNew);
            if (quote.PaymentMode == ShippingPaymentModeEnum.ReceiverPays &&
                PastilFreeDeliveryRules.Qualifies(cartStore.Price, cartStore.Cart.RebatePrice, quote.Provider))
                return new BaseResultDto(false, Resource.Notification.ShippingQuoteExpiredFetchNew);
            if (cartStore.ShippingQuotedPrice != quote.Price ||
                cartStore.ShippingProvider != quote.Provider ||
                cartStore.ShippingPaymentMode != quote.PaymentMode)
                return new BaseResultDto(false, Resource.Notification.ShippingQuoteInfoInvalid);
            if (!string.Equals(
                    quote.RequestFingerprint,
                    CreateFingerprint(cartStore, address, delivery),
                    StringComparison.Ordinal))
                return new BaseResultDto(false, Resource.Notification.ShippingCartContentsChangedFetchNewQuote);

            var expectedPayablePrice = quote.PaymentMode == ShippingPaymentModeEnum.Prepaid ? quote.Price : 0;
            return cartStore.DeliveryPrice == expectedPayablePrice
                ? new BaseResultDto(true)
                : new BaseResultDto(false, Resource.Notification.ShippingCartAmountInvalid);
        }

        // اکسپرس: فعال بودن کلی + فروشگاه + ساعت کاری کلی + ساعت کاری خود فروشگاه + فاصله‌ی مجاز (فروشگاه/آدرس باید مختصات داشته باشند)
        private async Task<bool> IsExpressAvailableAsync(CartStore cartStore, Cart cart, DateTime nowUtc, CancellationToken cancellationToken)
        {
            if (!_options.Express.Enabled || cartStore.Store?.ExpressShippingEnabled != true)
                return false;
            if (!ShippingExpressRules.IsOpen(nowUtc, _options.Express.OpenTime, _options.Express.CloseTime))
                return false;
            if (cartStore.Store.Location == null || cart.Address?.Location == null)
                return false;
            var distanceKm = ShippingGeoRules.DistanceKm(
                cartStore.Store.Location.Y, cartStore.Store.Location.X,
                cart.Address.Location.Y, cart.Address.Location.X);
            if (!ShippingExpressRules.IsWithinDistance(distanceKm, _options.Express.MaxDistanceKm))
                return false;
            return await _workingHourService.IsOpenAsync(cartStore.StoreId, nowUtc, cancellationToken);
        }

        // اضافه‌ی اکسپرس = مبلغ سطح boost میاره (طبق GET /boost-levels/)؛ اگر Boost/سطحی نبود، مبلغ ثابت پاستیل
        private async Task<double> GetExpressSurchargeAsync(IShippingProvider provider, CancellationToken cancellationToken)
        {
            (int Level, double Amount)? boost = null;
            if (_options.Express.UseBoost && provider is IBoostCapableShippingProvider boostProvider)
            {
                var levels = await boostProvider.GetBoostLevelsAsync(cancellationToken);
                boost = ShippingExpressRules.ChooseBoost(
                    levels.Select(item => (item.Level, item.Amount)).ToList(), _options.Express.BoostLevel);
            }
            return ShippingExpressRules.Surcharge(boost, _options.Express.FallbackSurchargeToman);
        }

        private double GetMaxDistanceKm(ShippingProviderEnum provider) => provider switch
        {
            ShippingProviderEnum.Miare => _options.Miare.MaxDistanceKm,
            ShippingProviderEnum.AloPeyk => _options.AloPeyk.MaxDistanceKm,
            ShippingProviderEnum.Tipax => _options.Tipax.MaxDistanceKm,
            ShippingProviderEnum.SnappBox => _options.SnappBox.MaxDistanceKm,
            _ => 0
        };

        private ShippingProviderQuoteRequest CreateProviderRequest(
            Cart cart,
            CartStore cartStore,
            ShippingProviderEnum provider)
        {
            var products = cartStore.CartItems.Select(item => new
            {
                Count = Math.Max(1, item.Count),
                Product = item.ProductItem.Product
            }).ToList();
            var totalGrams = products.Sum(item =>
                (decimal)(item.Product.ShippingWeightGrams ?? _options.DefaultWeightGrams) * item.Count);
            if (totalGrams > int.MaxValue || totalGrams < 0) return null;
            var weight = (int)totalGrams;

            return new ShippingProviderQuoteRequest
            {
                StoreId = cartStore.StoreId,
                Provider = provider,
                OriginLatitude = cartStore.Store.Location.Y,
                OriginLongitude = cartStore.Store.Location.X,
                OriginCityId = cartStore.Store.CityId,
                OriginCityName = cartStore.Store.City?.Name,
                OriginStateName = cartStore.Store.City?.State?.Name,
                DestinationCityId = cart.Address.CityId,
                DestinationCityName = cart.Address.City?.Name,
                DestinationStateName = cart.Address.City?.State?.Name,
                DestinationLatitude = cart.Address.Location?.Y ?? 0,
                DestinationLongitude = cart.Address.Location?.X ?? 0,
                WeightGrams = provider == ShippingProviderEnum.Tipax ? weight : Math.Max(weight, _options.DefaultWeightGrams),
                LengthCm = products.Max(item => item.Product.ShippingLengthCm ?? _options.DefaultLengthCm),
                WidthCm = products.Max(item => item.Product.ShippingWidthCm ?? _options.DefaultWidthCm),
                HeightCm = products.Sum(item =>
                    (item.Product.ShippingHeightCm ?? _options.DefaultHeightCm) * item.Count),
                DeclaredValue = cartStore.Price
            };
        }

        private async Task<ShippingQuoteVDto> SaveQuoteAsync(
            Cart cart,
            CartStore cartStore,
            Delivery delivery,
            ShippingPaymentModeEnum paymentMode,
            double price,
            string externalQuoteId,
            DateTime now,
            CancellationToken cancellationToken,
            bool isExpress = false,
            double expressSurcharge = 0)
        {
            var quote = new ShippingQuote
            {
                Token = Guid.NewGuid(),
                UserId = cart.UserId.Value,
                CartStoreId = cartStore.Id,
                AddressId = cart.AddressId.Value,
                DeliveryId = delivery.Id,
                Provider = delivery.ShippingProvider,
                PaymentMode = paymentMode,
                Status = ShippingQuoteStatusEnum.Active,
                Price = Math.Max(0, price),
                IsExpress = isExpress,
                ExpressSurcharge = isExpress ? expressSurcharge : 0,
                Currency = "IRT",
                ExternalQuoteId = externalQuoteId,
                RequestFingerprint = CreateFingerprint(cartStore, cart.Address, delivery),
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddMinutes(Math.Clamp(_options.QuoteTtlMinutes, 1, 30))
            };
            await _context.ShippingQuotes.AddAsync(quote, cancellationToken);

            var discount = PastilFreeDeliveryRules.Discount(cartStore.Price, cart.RebatePrice,
                delivery.ShippingProvider, paymentMode, quote.Price);
            return new ShippingQuoteVDto
            {
                QuoteToken = quote.Token,
                DeliveryId = delivery.Id,
                DeliveryName = delivery.DeliveryType?.Name,
                Provider = delivery.ShippingProvider,
                PaymentMode = paymentMode,
                QuotedPrice = quote.Price,
                PayableDeliveryPrice = paymentMode == ShippingPaymentModeEnum.Prepaid ? quote.Price - discount : 0,
                PastilDeliveryDiscount = discount,
                PayAtDestination = paymentMode == ShippingPaymentModeEnum.ReceiverPays,
                Currency = quote.Currency,
                ExpiresAtUtc = quote.ExpiresAtUtc,
                RequiresSlot = delivery.ShippingProvider == ShippingProviderEnum.Miare && !isExpress,
                IsExpress = isExpress,
                ExpressSurcharge = isExpress ? expressSurcharge : 0,
                ExpressText = isExpress ? ShippingExpressRules.DeliveryText(_options.Express.DeliveryMinHours, _options.Express.DeliveryMaxHours) : null
            };
        }

        private static string CreateFingerprint(CartStore cartStore, Address address, Delivery delivery)
        {
            var value = $"{cartStore.Id}:{address.Id}:{delivery.Id}:{cartStore.ItemCount}:{cartStore.Price}";
            if (delivery.ShippingProvider == ShippingProviderEnum.Tipax)
            {
                // شناسه و جمع سبد ممکن است با تعویض یک کالای هم‌قیمت ثابت بماند.
                value = JsonSerializer.Serialize(new
                {
                    cartStore.Id, AddressId = address.Id, DeliveryId = delivery.Id, cartStore.Price,
                    OriginCityId = cartStore.Store.CityId, DestinationCityId = address.CityId,
                    Items = cartStore.CartItems.OrderBy(item => item.ProductItemId).Select(item => new
                    {
                        item.ProductItemId, item.Count, item.ProductItem.Product.ShippingWeightGrams,
                        item.ProductItem.Product.ShippingLengthCm, item.ProductItem.Product.ShippingWidthCm,
                        item.ProductItem.Product.ShippingHeightCm
                    })
                });
            }
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        }

        private static BaseResultDto<List<ShippingQuoteVDto>> Failed(string message) =>
            new(false, message, new List<ShippingQuoteVDto>());
    }
}
