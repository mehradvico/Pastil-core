using Application.Common.Analytics;
using Application.Common.Interface;
using Application.Services.Order.PaymentSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;

namespace Api.Areas.EndUser.Controllers;

[Area("EndUser")]
[Route("api/[area]/[controller]")]
[ApiController]
[Authorize]
public sealed class PaymentAnalyticsReceiptController(IPaymentAnalyticsReceiptService receipts, ICurrentUserHelper user) : ControllerBase
{
    public sealed class Locator
    {
        public string? PaymentId { get; set; }
        public string? PaymentCode { get; set; }
    }

    [HttpPost]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Post([FromBody] Locator? locator, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var owner = user.CurrentUser?.UserId ?? 0;
        if (owner <= 0)
            return Unauthorized();
        if (locator is null || (locator.PaymentId is null) == (locator.PaymentCode is null))
            return BadRequest();

        long? paymentId = null;
        if (locator.PaymentId is not null)
        {
            var id = PaymentAnalyticsReceiptRules.CanonicalPaymentId(locator.PaymentId);
            if (id is null)
                return BadRequest();
            paymentId = long.Parse(id, CultureInfo.InvariantCulture);
        }
        else if (!PaymentAnalyticsReceiptRules.ValidPaymentCode(locator.PaymentCode))
        {
            return BadRequest();
        }

        var receipt = await receipts.FindAsync(owner, paymentId, locator.PaymentCode, ct);
        return receipt is null ? NotFound() : Ok(receipt);
    }
}
