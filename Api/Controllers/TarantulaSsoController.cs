using Api.Services.TarantulaSso;
using Application.Common.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;

namespace Api.Controllers;

// Outside the Admin area: its anonymous exchange requires possession of a one-use code AND browser-bound verifier.
[ApiController]
[Route("api/tarantula-sso")]
public sealed class TarantulaSsoController(TarantulaSsoTickets tickets,IDataBaseContext db,IConfiguration configuration):ControllerBase
{
    public sealed record RedeemRequest(string Code,string State,string Verifier,string Audience);
    [HttpPost("redeem")]
    [AllowAnonymous]
    [EnableRateLimiting("TarantulaSso")]
    [RequestSizeLimit(2048)]
    public async Task<IActionResult> Redeem(RedeemRequest? body,CancellationToken ct)
    {
        Response.Headers.CacheControl="no-store";
        if(body is null)return BadRequest();
        string audience;try{audience=TarantulaSsoTickets.Origin(configuration);}catch(InvalidOperationException){return StatusCode(503);}
        if(body.Audience!=audience)return Unauthorized();
        var ticket=tickets.Consume(body.Code,body.State,body.Verifier,audience);if(ticket is null)return Unauthorized();
        // Recheck current DB identity and original session, including logout/revocation between issue and exchange.
        var token=await db.UserTokens.AsNoTracking().Include(row=>row.User).FirstOrDefaultAsync(row=>row.UserId==ticket.UserId&&row.TokenHash==ticket.TokenHash&&!row.Deleted&&row.TokenExp>DateTime.UtcNow,ct);
        if(token is null||!SuperAdminIdentity.Matches(token.User,configuration))return Unauthorized();
        var name=((token.User.FirstName??"")+" "+(token.User.LastName??"")).Trim();
        return Ok(new{uid=ticket.UserId,name=name.Length>0?name:"ادمین اصلی",superAdmin=true});
    }
}
