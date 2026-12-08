using Api.Services.TarantulaSso;
using Application.Services.Accounting.UserTokenSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Controllers;

[ApiController]
[Route("api/tarantula-sso")]
public sealed class TarantulaSsoController(TarantulaSsoTickets tickets, ITarantulaSessionReader sessions, IConfiguration configuration) : ControllerBase
{
    public sealed record RedeemRequest(string Code, string State, string Verifier, string Audience);

    [HttpPost("redeem")]
    [AllowAnonymous]
    [EnableRateLimiting("TarantulaSso")]
    [RequestSizeLimit(2048)]
    public async Task<IActionResult> Redeem(RedeemRequest? body, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (body is null)
            return BadRequest();

        string audience;
        try
        {
            audience = TarantulaSsoTickets.Origin(configuration);
        }
        catch (InvalidOperationException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (body.Audience != audience)
            return Unauthorized();

        var ticket = tickets.Consume(body.Code, body.State, body.Verifier, audience);
        if (ticket is null)
            return Unauthorized();

        var name = await sessions.FindVerifiedAdminNameAsync(ticket.UserId, ticket.TokenHash, ct);
        if (name is null)
            return Unauthorized();

        return Ok(new { uid = ticket.UserId, name, superAdmin = true });
    }
}
