using Application.Services.Order.ShippingSrv;
using Application.Services.Order.ShippingSrv.Provider;
using Entities.Entities.ShippingField;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Application.Tests.Shipping;

public class ShippingProviderTests
{
    [Fact]
    public async Task AloPeyk_TestMode_ReturnsDeterministicPositiveQuote()
    {
        var provider = new AloPeykShippingProvider(Options.Create(new ShippingOptions
        {
            TestMode = true,
            AloPeyk = new ShippingProviderOptions { Enabled = true }
        }));

        var result = await provider.GetQuoteAsync(CreateRequest(ShippingProviderEnum.AloPeyk));

        Assert.True(result.IsSuccess);
        Assert.True(result.Price > 0);
        Assert.StartsWith("TEST-AloPeyk-", result.ExternalQuoteId);
        Assert.Equal("IRT", result.Currency);
    }

    [Fact]
    public async Task Provider_ProductionWithoutCredentials_FailsClosed()
    {
        var provider = new SnappBoxShippingProvider(Options.Create(new ShippingOptions
        {
            TestMode = false,
            SnappBox = new ShippingProviderOptions { Enabled = true }
        }));

        var result = await provider.GetQuoteAsync(CreateRequest(ShippingProviderEnum.SnappBox));

        Assert.False(result.IsSuccess);
        Assert.Equal(0, result.Price);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public async Task Tipax_PricesEachPaymentModeAndConvertsTheCarrierRateToToman()
    {
        var options = Options.Create(new ShippingOptions
        {
            TestMode = true,
            Tipax = new TipaxProviderOptions
            {
                Enabled = true, Username = "fixture", Password = "fixture", WebhookSecret = "fixture",
                CallbackUrl = "https://example.org/api/webhooks/tipax", PackType = 20, PackageContentId = 9
            }
        });
        using var http = new TipaxFixture();
        var api = new TipaxApiClient(http, options);
        var provider = new TipaxShippingProvider(api, options);
        var request = CreateRequest(ShippingProviderEnum.Tipax);
        request.OriginCityId = 1;
        request.DestinationCityId = 2;
        request.OriginCityName = "کرج";
        request.OriginStateName = "البرز";
        request.DestinationCityName = request.DestinationStateName = "تهران";
        request.WeightGrams = 2500;
        request.PaymentMode = ShippingPaymentModeEnum.Prepaid;
        var prepaid = await provider.GetQuoteAsync(request);
        request.PaymentMode = ShippingPaymentModeEnum.ReceiverPays;
        var receiver = await provider.GetQuoteAsync(request);

        Assert.True(prepaid.IsSuccess, prepaid.ErrorMessage);
        Assert.True(receiver.IsSuccess, receiver.ErrorMessage);
        Assert.Equal(12000d, prepaid.Price);
        Assert.Equal(14000d, receiver.Price);
        Assert.Equal("IRT", prepaid.Currency);
        Assert.Equal("زمینی", TipaxShippingProvider.GetQuotedServiceTitle(prepaid.ExternalQuoteId));
        Assert.NotEqual(prepaid.ExternalQuoteId, receiver.ExternalQuoteId);
    }

    private sealed class TipaxFixture : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path != "/Token") Assert.Equal("fixture-token", request.Headers.Authorization?.Parameter);
            object body;
            switch (path)
            {
                case "/Token":
                    body = new { access_token = "fixture-token", expires_in = 300 };
                    break;
                case "/api/OM/v4/Cities/plusstate":
                    body = new[] { new { id = 41, title = "كرج", stateTitle = "البرز" }, new { id = 87, title = "تهران", stateTitle = "تهران" } };
                    break;
                case "/api/OM/v4/Pricing/GetServicesBetweenCities":
                    body = new { isSuccess = true, data = new { status = 1, serviceList = new[] { new { serviceId = 1, serviceKind = "اکسپرس" } } } };
                    break;
                case "/api/OM/v4/Pricing":
                    var payload = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                    var parcel = payload.GetProperty("packageInputs")[0];
                    Assert.Equal(41, parcel.GetProperty("origin").GetProperty("cityId").GetInt32());
                    Assert.Equal(87, parcel.GetProperty("destination").GetProperty("cityId").GetInt32());
                    Assert.Equal(5, parcel.GetProperty("serviceId").GetInt32());
                    Assert.Equal(2.5m, parcel.GetProperty("weight").GetDecimal());
                    Assert.Equal(10000000, parcel.GetProperty("packageValue").GetInt64());
                    var payment = parcel.GetProperty("paymentType").GetInt32();
                    Assert.Contains(payment, new[] { 10, 20 });
                    body = new[] { new { regularRate = new { serviceId = 5, serviceTitle = "زمینی", finalPrice = payment == 10 ? 120000 : 140000 } } };
                    break;
                default:
                    throw new InvalidOperationException(path);
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
        }
    }

    [Fact]
    public async Task Miare_CreateShipment_WithoutCredentials_FailsClosed()
    {
        var provider = new MiareShippingProvider(Options.Create(new ShippingOptions
        {
            TestMode = false,
            Miare = new ShippingProviderOptions { Enabled = true }
        }), NullLogger<MiareShippingProvider>.Instance);

        var result = await provider.CreateShipmentAsync(new ShippingProviderShipmentRequest
        {
            OrderId = "ORD-1",
            StoreId = 1,
            Provider = ShippingProviderEnum.Miare,
            RecipientName = "علی علوی",
            RecipientMobile = "09123456789",
            RecipientAddress = "تهران",
            PickupName = "فروشگاه تست",
            PickupPhone = "09120000000",
            OriginLatitude = 35.7219,
            OriginLongitude = 51.3347,
            DestinationLatitude = 35.6892,
            DestinationLongitude = 51.3890
        });

        Assert.False(result.IsSuccess);
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public async Task Miare_Disabled_FailsClosed()
    {
        var provider = new MiareShippingProvider(Options.Create(new ShippingOptions
        {
            TestMode = true,
            Miare = new ShippingProviderOptions { Enabled = false }
        }), NullLogger<MiareShippingProvider>.Instance);

        var result = await provider.CreateShipmentAsync(new ShippingProviderShipmentRequest
        {
            OrderId = "ORD-1",
            StoreId = 1,
            Provider = ShippingProviderEnum.Miare
        });

        Assert.False(result.IsSuccess);
    }

    private static ShippingProviderQuoteRequest CreateRequest(ShippingProviderEnum provider) => new()
    {
        Provider = provider,
        StoreId = 1,
        OriginLatitude = 35.7219,
        OriginLongitude = 51.3347,
        DestinationLatitude = 35.6892,
        DestinationLongitude = 51.3890,
        WeightGrams = 1000,
        LengthCm = 20,
        WidthCm = 20,
        HeightCm = 20,
        DeclaredValue = 1000000
    };
}
