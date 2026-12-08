using Application.Common.Interface;
using Application.Services.ReservationCancellationSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Provider.Controllers;

[Area("Provider"), Route("api/[area]/[controller]"), ApiController, Authorize]
public sealed class ReservationCancellationController(ReservationCancellationService service, ICurrentUserHelper current) : ControllerBase
{
    [HttpGet("{kind}/{id:long}")]
    public async Task<IActionResult> Get(string kind, long id, CancellationToken ct) =>
        Ok(await service.GetAsync(kind, id, current.CurrentUser.UserId, ct));

    [HttpPost("{kind}/{id:long}")]
    public async Task<IActionResult> RequestCancellation(string kind, long id, CancellationReason dto, CancellationToken ct) =>
        Ok(await service.RequestAsync(kind, id, current.CurrentUser.UserId, dto?.Reason, ct));
}
