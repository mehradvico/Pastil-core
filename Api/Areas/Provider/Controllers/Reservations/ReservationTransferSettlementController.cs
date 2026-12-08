using Application.Common.CurrentUser;
using Application.Common.Interface;
using Application.Services.ReservationTransferSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Provider.Controllers;

[Area("Provider"), ApiController, Authorize, Route("api/[area]/[controller]/{kind}/{id:long}")]
public class ReservationTransferSettlementController(TransferSettlementService service, ICurrentUserHelper current) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(string kind, long id, CancellationToken ct) =>
        Ok(await service.ReadAsync(kind, id, current.CurrentUser.UserId, SettlementAudience.Provider, ct));

    [HttpPost("Collect")]
    public async Task<IActionResult> Collect(string kind, long id, TransferCollectionInput input, CancellationToken ct) =>
        Ok(await service.CollectAsync(kind, id, current.CurrentUser.UserId, ProviderActingContext.RealUserId(current.CurrentUser), input, ct));
}
