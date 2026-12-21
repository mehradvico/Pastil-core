using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.Order.PaymentSrv.Iface;
using Application.Services.TripSrv.TripSrv.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.EndUser.Controllers;

[Area("EndUser")]
[Route("api/[area]/[controller]")]
[ApiController]
[Authorize]
public class TripCheckoutController(IPaymentService payments, ICurrentUserHelper currentUser) : ControllerBase
{
    /// <summary>برآورد مبلغ ثبت یا افزودن خدمات به سفر مستقل پت‌رسان</summary>
    [HttpPost("quote")]
    [ProducesResponseType(typeof(BaseResultDto<TripCheckoutQuote>), 200)]
    public async Task<IActionResult> Quote(TripCheckoutRequest request) =>
        Ok(await payments.QuoteTripCheckoutAsync(request, currentUser.CurrentUser.UserId));

    /// <summary>شروع پرداخت سفر یا خدمات تکمیلی پت‌رسان</summary>
    [HttpPost]
    [ProducesResponseType(typeof(BaseResultDto<TripCheckoutStatus>), 200)]
    public async Task<IActionResult> Start(TripCheckoutStartRequest request) =>
        Ok(await payments.StartTripCheckoutAsync(request, currentUser.CurrentUser.UserId));

    /// <summary>پیگیری نتیجهٔ پرداخت و دریافت شناسهٔ سفر پس از اعمال پرداخت</summary>
    [HttpGet("{checkoutId:guid}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(BaseResultDto<TripCheckoutStatus>), 200)]
    public async Task<IActionResult> Get(Guid checkoutId) =>
        Ok(await payments.GetTripCheckoutAsync(checkoutId, currentUser.CurrentUser.UserId));
}
