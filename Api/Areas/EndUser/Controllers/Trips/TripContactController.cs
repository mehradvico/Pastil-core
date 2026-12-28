using Application.Common.Interface;
using Application.Services.TripSrv.TripSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.EndUser.Controllers;

[ApiController, Authorize, Area("EndUser"), Route("api/[area]/Trip/{tripId:long}/contact")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TripContactController(IDataBaseContext db, ICurrentUserHelper currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(long tripId)
    {
        var access = await new TripCustomerContact(db).FindAsync(tripId, currentUser.CurrentUser.UserId);
        return Ok(new { available = access != null, phone = access?.Phone,
            remainingSeconds = access?.Until is DateTime until ? (long?)Math.Max(0, Math.Ceiling((until - DateTime.Now).TotalSeconds)) : null });
    }

    [HttpPost("call")]
    public async Task<IActionResult> Call(long tripId)
    {
        var id = await new TripCustomerContact(db).StartAsync(tripId, currentUser.CurrentUser.UserId);
        if (id == null) return NotFound();
        return Ok(new { sessionId = id.Value });
    }
}
