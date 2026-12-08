using Application.Common.Interface;
using Application.Services.ReservationTransferSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers;

[Area("Admin"), ApiController, Authorize(Policy = global::Api.Authorization.PolicyNames.AdminOnly), Route("api/[area]/[controller]/{kind}/{id:long}")]
public class ReservationTransferSettlementController(TransferSettlementService service, ICurrentUserHelper current) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(string kind, long id, CancellationToken ct) =>
        Ok(await service.ReadAsync(kind, id, current.CurrentUser.UserId, SettlementAudience.Admin, ct));
}
