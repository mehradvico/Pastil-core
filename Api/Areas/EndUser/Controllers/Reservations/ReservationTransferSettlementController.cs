using Application.Common.Interface;
using Application.Services.Dto;
using Application.Services.Order.PaymentSrv.Iface;
using Application.Services.ReservationTransferSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.EndUser.Controllers;

[Area("EndUser"), ApiController, Authorize, Route("api/[area]/[controller]/{kind}/{id:long}")]
public class ReservationTransferSettlementController(TransferSettlementService service, IPaymentService payments, ICurrentUserHelper current) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(string kind, long id, CancellationToken ct) =>
        Ok(await service.ReadAsync(kind, id, current.CurrentUser.UserId, SettlementAudience.Booker, ct));

    [HttpPost("Pay")]
    public async Task<IActionResult> Pay(string kind, long id, TransferPaymentInput input, CancellationToken ct)
    {
        var user = current.CurrentUser;
        var checkout = await service.CheckoutAsync(kind, id, user.UserId, input, ct);
        if (!checkout.IsSuccess) return Ok(checkout);
        checkout.Data.User = new UserMinVDto { Id = user.UserId, Mobile = user.Mobile, Email = user.Email };
        return Ok(await payments.StartPayment(checkout.Data));
    }
}
