using Api.Hubs;
using Application.Common.Interface;
using Application.Services.TripSrv.TripSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Api.Areas.EndUser.Controllers;

[ApiController, Authorize, Area("EndUser"), Route("api/[area]/Trip/{tripId:long}/contact/call/{sessionId:long}")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TripCallController(IDataBaseContext db, ICurrentUserHelper currentUser,
    CallSessionTracker tracker, IHubContext<CallHub> hub) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(long tripId, long sessionId)
    {
        var customer = currentUser.CurrentUser.UserId;
        var access = await new TripCustomerContact(db).FindAsync(tripId, customer);
        if (access == null) return NotFound();
        var now = DateTime.Now;
        var session = await db.OnlineSessions.AsNoTracking().Where(s => s.Id == sessionId && s.TripId == tripId &&
            s.EndDate == null && s.ExpireDate > now &&
            (s.InitiatorUserId == customer && s.TargetUserId == access.DriverUserId ||
             s.TargetUserId == customer && s.InitiatorUserId == access.DriverUserId))
            .Select(s => new { s.TargetUserId, s.CreateDate, s.CallStartDate }).SingleOrDefaultAsync();
        if (session == null) return NotFound();
        var remaining = Math.Max(0, (int)Math.Ceiling((session.CreateDate.AddMinutes(1) - now).TotalSeconds));
        return Ok(new { access.DriverName, access.PicturePath, incoming = session.TargetUserId == customer,
            ringing = remaining > 0 && tracker.IsWaiting(-sessionId, customer), remainingSeconds = remaining });
    }

    [HttpPost("decline")]
    [HttpPost("~/api/Driver/Trip/{tripId:long}/contact/call/{sessionId:long}/decline")]
    public async Task<IActionResult> Decline(long tripId, long sessionId)
    {
        var recipient = currentUser.CurrentUser.UserId;
        if (!await db.OnlineSessions.AsNoTracking().AnyAsync(s => s.Id == sessionId && s.TripId == tripId &&
            s.TargetUserId == recipient && s.EndDate == null)) return NoContent();
        if (!tracker.TakeWaiting(-sessionId, recipient)) return NoContent();
        var closed = await db.OnlineSessions.Where(s => s.Id == sessionId && s.TripId == tripId &&
                s.TargetUserId == recipient && s.CallStartDate == null && s.EndDate == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.EndDate, (DateTime?)DateTime.Now));
        if (closed > 0)
        {
            tracker.RemoveCall(-sessionId);
            await hub.Clients.Group($"call-{-sessionId}").SendAsync("callEnded");
        }
        return NoContent();
    }
}
