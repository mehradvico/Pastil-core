using Api.Authorization;
using Api.Services.TarantulaSso;
using Application.Common.Helpers;
using Application.Common.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Areas.Admin.Controllers;

/// <summary>ورود یکپارچه به تارانتولا</summary>
[ApiController]
[Area("Admin")]
[Route("api/Admin/tarantula-sso")]
[Authorize(Policy=PolicyNames.SuperAdminOnly)]
public sealed class TarantulaSsoController(TarantulaSsoTickets tickets,IConfiguration configuration):ControllerBase
{
    public sealed record IssueRequest(string State,string Challenge);

    /// <summary>صدور مجوز ورود به تارانتولا</summary>
    [HttpPost("issue")]
    [EnableRateLimiting("TarantulaSso")]
    [RequestSizeLimit(2048)]
    public IActionResult Issue(IssueRequest? body)
    {
        Response.Headers.CacheControl="no-store";
        if(body is null)return BadRequest();
        if(!SuperAdminIdentity.IsVerified(HttpContext))return Forbid();
        if(!TarantulaSsoTickets.Proof(body.State)||!TarantulaSsoTickets.Proof(body.Challenge))return BadRequest();
        if(!long.TryParse(User.FindFirst("UserId")?.Value,out var uid)||uid<1||uid>int.MaxValue||!long.TryParse(User.FindFirst("exp")?.Value,out var exp))return Unauthorized();
        var header=Request.Headers.Authorization.ToString();if(!header.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase))return Unauthorized();
        var expiration=DateTimeOffset.UtcNow.AddSeconds(45);if(exp<expiration.ToUnixTimeSeconds())expiration=DateTimeOffset.FromUnixTimeSeconds(exp);
        if(expiration<=DateTimeOffset.UtcNow)return Unauthorized();
        string audience;try{audience=TarantulaSsoTickets.Origin(configuration);}catch(InvalidOperationException){return StatusCode(503);}
        var code=tickets.Issue(new(uid,header[7..].Trim().Tosha256Hash(),body.State,body.Challenge,audience,expiration));
        return code is null?StatusCode(429):Ok(new{code,expiresAt=expiration});
    }
}
