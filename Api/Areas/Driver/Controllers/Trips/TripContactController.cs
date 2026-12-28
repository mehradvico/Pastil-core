using Application.Common.Interface;
using Application.Services.TripSrv.TripSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Driver.Controllers;

[ApiController, Authorize, Area("Driver"), Route("api/[area]/Trip/{tripId:long}/contact")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TripContactController(IDataBaseContext db, ICurrentUserHelper currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(long tripId)
    {
        if (currentUser.CurrentUser?.DriverId is not > 0) return Forbid();
        var access = await new TripCustomerContact(db).FindAsync(tripId, currentUser.CurrentUser.UserId, driver: true);
        return Ok(new { available = access != null, remainingSeconds = access?.Until is DateTime until
            ? (long?)Math.Max(0, Math.Ceiling((until - DateTime.Now).TotalSeconds)) : null });
    }

    [HttpPost("call")]
    public async Task<IActionResult> Call(long tripId)
    {
        if (currentUser.CurrentUser?.DriverId is not > 0) return Forbid();
        var id = await new TripCustomerContact(db).StartAsync(tripId, currentUser.CurrentUser.UserId, driver: true);
        return id.HasValue ? Ok(new { sessionId = id.Value }) : NotFound();
    }
}
