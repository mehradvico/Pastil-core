using Application.Services.Order.PaymentGatewaySrv.Gateways;
using Entities.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Text;
using Xunit;

namespace Application.Tests.Payment;

public class ZarinPalVerifyTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;
        public int Calls { get; private set; }

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
            : this((request, _) => Task.FromResult(respond(request))) { }

        public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
            => _respond = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return _respond(request, cancellationToken);
        }
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static async Task<(Application.Services.Order.PaymentGatewaySrv.Dto.GatewayCallbackResultDto Result, int Calls)> Verify(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new StubHandler(respond);
        var gateway = new ZarinPalGateway(new HttpClient(handler), null, NullLogger<ZarinPalGateway>.Instance);
        var result = await gateway.VerifyStoredAuthorityAsync(new Entities.Entities.Payment { Id = 1, Token = "A000000000000000000000000000abc", Amount = 182000 }, new Merchant { MerchantNo = "m" });
        return (result, handler.Calls);
    }

    [Fact]
    public async Task SlowStart_TimesOutWithoutRequestingAnotherAuthority()
    {
        using var handler = new StubHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(12), cancellationToken);
            return Json("{\"data\":{\"authority\":\"late-authority\"}}");
        });
        using var client = new HttpClient(handler);
        var gateway = new ZarinPalGateway(client, null, NullLogger<ZarinPalGateway>.Instance);
        var result = await gateway.StartAsync(new Application.Services.Order.PaymentSrv.Dto.PaymentStartDto
        {
            Amount = 10000,
            CallbackUrl = "https://example.test/callback"
        }, new Merchant { MerchantNo = "m" });

        Assert.False(result.IsSuccess);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task SlowBrowserCallback_TimesOutAndKeepsPaymentPending()
    {
        using var handler = new StubHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(8), cancellationToken);
            return Json("{\"data\":{\"code\":100,\"ref_id\":5},\"errors\":[]}");
        });
        using var client = new HttpClient(handler);
        var gateway = new ZarinPalGateway(client, null, NullLogger<ZarinPalGateway>.Instance);
        var request = new Microsoft.AspNetCore.Http.DefaultHttpContext().Request;
        request.QueryString = new Microsoft.AspNetCore.Http.QueryString("?Status=OK&Authority=stored-authority");
        var result = await gateway.CallbackAsync(
            new Entities.Entities.Payment { Id = 1, Token = "stored-authority", Amount = 10000 },
            new Merchant { MerchantNo = "m" }, request);

        Assert.True(result.IsPending);
        Assert.False(result.IsSuccess);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task Code100_IsSuccess()
    {
        var (result, calls) = await Verify(_ => Json("{\"data\":{\"code\":100,\"ref_id\":93620525201},\"errors\":[]}"));
        Assert.True(result.IsSuccess);
        Assert.False(result.IsPending);
        Assert.Equal("93620525201", result.RefNumber);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Code101_AlreadyVerified_IsSuccess()
    {
        var (result, _) = await Verify(_ => Json("{\"data\":{\"code\":101,\"ref_id\":93620525201},\"errors\":[]}"));
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task DefinitiveNegativeAnswer_IsFailure_NotPending()
    {
        var (result, calls) = await Verify(_ => Json("{\"data\":[],\"errors\":{\"code\":-53,\"message\":\"x\"}}"));
        Assert.False(result.IsSuccess);
        Assert.False(result.IsPending);
        Assert.Equal("-53", result.Description);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task NetworkError_IsPending_AfterRetry_NotFailed()
    {
        var (result, calls) = await Verify(_ => throw new HttpRequestException("boom"));
        Assert.False(result.IsSuccess);
        Assert.True(result.IsPending);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ServerError_IsPending()
    {
        var (result, _) = await Verify(_ => Json("{\"message\":\"bad gateway\"}", HttpStatusCode.BadGateway));
        Assert.True(result.IsPending);
    }

    [Fact]
    public async Task GarbageBody_IsPending()
    {
        var (result, _) = await Verify(_ => Json("<html>oops</html>"));
        Assert.True(result.IsPending);
    }

    [Fact]
    public async Task FirstAttemptFails_SecondSucceeds()
    {
        var attempt = 0;
        var (result, calls) = await Verify(_ => ++attempt == 1
            ? throw new TaskCanceledException()
            : Json("{\"data\":{\"code\":101,\"ref_id\":5},\"errors\":[]}"));
        Assert.True(result.IsSuccess);
        Assert.Equal(2, calls);
    }
}
