using Application.Services.Accounting.PetMicrochipSrv;
using Entities.Entities.ShippingField;
using Microsoft.Extensions.Options;
using System;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using static Application.Services.Order.ShippingSrv.Provider.TipaxApiClient;

namespace Application.Services.Order.ShippingSrv.Provider;

public sealed class TipaxShippingProvider : IShippingProvider
{
    private readonly TipaxApiClient _api;
    private readonly TipaxProviderOptions _options;
    public ShippingProviderEnum Provider => ShippingProviderEnum.Tipax;

    public TipaxShippingProvider(TipaxApiClient api, IOptions<ShippingOptions> options)
    {
        _api = api;
        _options = options.Value.Tipax;
    }

    public static string GetQuotedServiceTitle(string externalQuoteId) => TipaxParcel.Read(externalQuoteId)?.ServiceTitle;

    public static string SenderMobile(string storeMobile, string storePhone) =>
        PetMicrochipRules.NormalizeMobile(storeMobile) ?? PetMicrochipRules.NormalizeMobile(storePhone);

    public static bool MatchesQuotedCities(string externalQuoteId, long? originCityId, long? destinationCityId) =>
        TipaxParcel.Read(externalQuoteId) is { } parcel && parcel.LocalOrigin == originCityId && parcel.LocalDestination == destinationCityId;

    public static bool IsDispatchAddressValid(string name, string phone, string address, string postalCode,
        double? latitude, double? longitude, bool sender)
    {
        try { Address(0, name, phone, address, postalCode, latitude, longitude, sender); return true; }
        catch (TipaxException) { return false; }
    }

    public async Task<ShippingProviderQuoteResult> GetQuoteAsync(ShippingProviderQuoteRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            _api.CheckQuoteConfiguration();
            var payment = TipaxParcel.PaymentCode(request.PaymentMode);
            if (request.OriginCityId is not > 0 || request.DestinationCityId is not > 0 ||
                request.WeightGrams <= 0 || request.LengthCm <= 0 || request.WidthCm <= 0 || request.HeightCm <= 0 ||
                !double.IsFinite(request.DeclaredValue) || request.DeclaredValue <= 0 ||
                request.DeclaredValue >= long.MaxValue / 10d || payment == 0)
                return ShippingProviderQuoteResult.Failed("مشخصات مرسوله یا روش پرداخت تیپاکس معتبر نیست.");
            long valueRials = checked((long)decimal.Round((decimal)request.DeclaredValue * 10m, 0, MidpointRounding.AwayFromZero));
            if (valueRials == 0) return ShippingProviderQuoteResult.Failed("ارزش مرسوله معتبر نیست.");

            var cities = await _api.CitiesAsync(request, cancellationToken);
            int service = cities.Origin == cities.Destination ? _options.IntracityServiceId : _options.IntercityServiceId;
            var available = await _api.CallAsync(HttpMethod.Post, "Pricing/GetServicesBetweenCities",
                new { sourceCityId = cities.Origin, destinationCityId = cities.Destination }, cancellationToken);
            // The coverage API identifies route services separately from the tariff IDs returned by Pricing.
            if ((TryProperty(available, "status", out _) && GetInt(available, "status") != 1) ||
                !TryProperty(available, "serviceList", out var list) || list.ValueKind != JsonValueKind.Array ||
                !list.EnumerateArray().Any(row => GetInt(row, "serviceId") == _options.RouteServiceId))
                return ShippingProviderQuoteResult.Failed("سرویس انتخاب‌شده تیپاکس در این مسیر ارائه نمی‌شود.");

            var parcel = new TipaxParcel(request.OriginCityId.Value, request.DestinationCityId.Value, cities.Origin,
                cities.Destination, service, payment, _options.PackType, _options.PackageContentId, _options.PackingId,
                request.WeightGrams, request.LengthCm, request.WidthCm, request.HeightCm, valueRials, null);
            var rates = await _api.CallAsync(HttpMethod.Post, "Pricing", new { packageInputs = new[] { parcel.Package() } }, cancellationToken);
            var rate = RateForService(rates, service);
            if (!TryProperty(rate, "finalPrice", out var price) || price.ValueKind != JsonValueKind.Number ||
                !price.TryGetDecimal(out var rials) || rials <= 0 ||
                (TryProperty(rate, "currency", out var currency) && currency.ValueKind != JsonValueKind.Null &&
                 (currency.ValueKind != JsonValueKind.String || !string.Equals(currency.GetString(), "IRR", StringComparison.OrdinalIgnoreCase))))
                return ShippingProviderQuoteResult.Failed("نرخ نهایی سرویس تیپاکس برای این روش پرداخت در دسترس نیست.");
            var title = GetString(rate, "serviceTitle");
            var snapshot = (parcel with { ServiceTitle = title }).Snapshot();
            return new ShippingProviderQuoteResult
            {
                IsSuccess = true, Price = (double)decimal.Ceiling(rials / 10m), Currency = "IRT",
                ServiceTitle = GetQuotedServiceTitle(snapshot), ExternalQuoteId = snapshot
            };
        }
        catch (TipaxException ex) { return ShippingProviderQuoteResult.Failed(ex.Message); }
        catch (OverflowException) { return ShippingProviderQuoteResult.Failed("مقادیر مرسوله برای تیپاکس معتبر نیست."); }
    }

    private static JsonElement RateForService(JsonElement result, int service)
    {
        // V4 prices one row per package, with one nested Rate per service class.
        if (result.ValueKind != JsonValueKind.Array || result.GetArrayLength() != 1) return default;
        var row = result[0];
        if (row.ValueKind != JsonValueKind.Object) return default;
        if (GetInt(row, "serviceId") == service && TryProperty(row, "finalPrice", out _)) return row;
        var matches = row.EnumerateObject().Select(property => property.Value)
            .Where(rate => GetInt(rate, "serviceId") == service && TryProperty(rate, "finalPrice", out _)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : default;
    }

    private sealed record RegisterOrder(TipaxPackage[] Packages, string TraceCode, string SecondaryTraceCode,
        [property: JsonPropertyName("SuccessCallbackUrl")] string SuccessCallbackUrl,
        [property: JsonPropertyName("FailureCallbackUrl")] string FailureCallbackUrl);

    public async Task<ShippingProviderShipmentResult> CreateShipmentAsync(ShippingProviderShipmentRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            _api.CheckQuoteConfiguration();
            var p = TipaxParcel.Read(request.ExternalQuoteId);
            if (p == null || request.OriginCityId != p.LocalOrigin || request.DestinationCityId != p.LocalDestination ||
                p.Payment != TipaxParcel.PaymentCode(request.PaymentMode) || !ValidReference(request.TraceCode))
                throw new TipaxException("اطلاعات سفارش با استعلام تیپاکس هم‌خوانی ندارد.");
            var origin = Address(p.Origin, request.PickupName, request.PickupPhone, request.PickupAddress,
                request.PickupPostalCode, request.OriginLatitude, request.OriginLongitude, true);
            var destination = Address(p.Destination, request.RecipientName, request.RecipientMobile, request.RecipientAddress,
                request.RecipientPostalCode, request.DestinationLatitude, request.DestinationLongitude, false);
            var package = p.Package() with { Origin = origin, Destination = destination, Cod = 0, CustomParcelTitle = request.TraceCode };
            var result = await _api.CallAsync(HttpMethod.Post, "OmOrder", new RegisterOrder(new[] { package },
                request.TraceCode, request.TraceCode, _options.CallbackUrl, _options.CallbackUrl), cancellationToken, mutation: true);
            var correlation = GetString(result, "correlationId");
            if (!ValidReference(correlation)) correlation = null;
            if (TryProperty(result, "trackingCodesWithTitles", out var codes) &&
                codes.ValueKind == JsonValueKind.Array && codes.GetArrayLength() == 1)
            {
                var row = codes[0];
                var code = GetString(row, "trackingCode");
                var title = GetString(row, "customTitle");
                if (ValidReference(code) && (string.IsNullOrEmpty(title) || title == request.TraceCode))
                    return new ShippingProviderShipmentResult
                    {
                        IsSuccess = true, RegistrationPending = true, ExternalShipmentId = code,
                        TrackingCode = code, CorrelationId = correlation
                    };
            }
            if (correlation != null)
                return new ShippingProviderShipmentResult { IsSuccess = true, RegistrationPending = true, CorrelationId = correlation };
            throw new TipaxException("نتیجه ثبت تیپاکس هنوز مشخص نیست؛ سفارش در حال پیگیری است.", true);
        }
        catch (TipaxException ex)
        {
            return new ShippingProviderShipmentResult { ErrorMessage = ex.Message, OutcomeUnknown = ex.OutcomeUnknown };
        }
    }

    private static TipaxAddress Address(int city, string name, string phone, string address, string postalCode,
        double? lat, double? lon, bool sender)
    {
        var mobile = PetMicrochipRules.NormalizeMobile(phone);
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(address) || mobile == null)
            throw new TipaxException("نام، نشانی کامل و موبایل معتبر فرستنده و گیرنده برای تیپاکس الزامی است.");
        if (!string.IsNullOrWhiteSpace(postalCode))
        {
            postalCode = new string(postalCode.Trim().Where(c => c != '-' && c != ' ')
                .Select(c => char.IsDigit(c) ? (char)('0' + char.GetNumericValue(c)) : c).ToArray());
            if (postalCode.Length != 10 || !postalCode.All(char.IsAsciiDigit))
                throw new TipaxException("کد پستی تیپاکس باید ده رقم باشد.");
        }
        else postalCode = null;
        if (sender || lat.HasValue || lon.HasValue)
        {
            if (!lat.HasValue || !lon.HasValue || !double.IsFinite(lat.Value) || !double.IsFinite(lon.Value) ||
                lat is < -90 or > 90 || lon is < -180 or > 180 || (lat == 0 && lon == 0))
                throw new TipaxException("مختصات آدرس تیپاکس معتبر نیست.");
        }
        return new TipaxAddress(city, address.Trim(), lat?.ToString("R", CultureInfo.InvariantCulture),
            lon?.ToString("R", CultureInfo.InvariantCulture), postalCode, new TipaxBeneficiary(name.Trim(), mobile));
    }

    public async Task<ShippingProviderCancelResult> CancelShipmentAsync(ShippingProviderCancelRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.TrackingCode;
        if (!ValidReference(code)) return ShippingProviderCancelResult.Failed("لغو مرسوله به بارکد تأییدشده تیپاکس نیاز دارد.");
        try
        {
            var result = await _api.CallAsync(HttpMethod.Put, "Parcels/Cancel/" + Uri.EscapeDataString(code), null, cancellationToken, mutation: true);
            // Swagger documents a string but gives no guaranteed success text. Unrecognized replies
            // leave the shipment cancellation pending until the carrier's tracking state confirms it.
            if (result.ValueKind == JsonValueKind.True ||
                (result.ValueKind == JsonValueKind.String && ConfirmedCancellation(result.GetString())) ||
                (TryProperty(result, "isSuccess", out var success) && success.ValueKind == JsonValueKind.True))
                return ShippingProviderCancelResult.Success();
            return ShippingProviderCancelResult.Failed("لغو مرسوله از طرف تیپاکس تأیید نشد.");
        }
        catch (TipaxException ex) { return ShippingProviderCancelResult.Failed(ex.Message); }
    }

    private static bool ConfirmedCancellation(string value)
    {
        var message = value?.Trim().TrimEnd('.', '!', '۔').Replace('ي', 'ی').Replace('ك', 'ک').Replace('‌', ' ');
        return string.Equals(message, "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(message, "cancelled", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(message, "canceled", StringComparison.OrdinalIgnoreCase) ||
            message is "مرسوله با موفقیت ابطال شد" or "مرسوله با موفقیت لغو شد" or "مرسوله لغو شد" or "مرسوله ابطال شد";
    }
}
