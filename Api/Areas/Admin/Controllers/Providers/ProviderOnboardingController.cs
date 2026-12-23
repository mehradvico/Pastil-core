using Application.Common.Security;
using Application.Common.Enumerable;
using Api.Http;
using Application.Common.Interface;
using Application.Services.ProviderSrvs.ProviderOnboardingSrv.Dto;
using Application.Services.ProviderSrvs.ProviderOnboardingSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers;

[Area("Admin")]
[Route("api/[area]/[controller]")]
[ApiController]
[Authorize]
public class ProviderOnboardingController(IProviderOnboardingAdminService onboarding, ICurrentUserHelper currentUser) : ControllerBase
{
    private bool IsFullAdmin => SuperAdminIdentity.IsBuiltInAdminRole(currentUser.CurrentUser?.RoleId);

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string kind = null, [FromQuery] string status = null,
        [FromQuery] bool countsOnly = false)
    {
        if (!IsFullAdmin) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(await onboarding.ListAsync(kind, status, countsOnly));
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id)
    {
        if (!IsFullAdmin) return Forbid();
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(await onboarding.FindAsync(id));
    }

    [HttpGet("documents/{documentId:long}")]
    public async Task<IActionResult> Document(long documentId)
    {
        if (!IsFullAdmin) return Forbid();
        var result = await onboarding.FindDocumentAsync(documentId);
        if (result.Status == ProviderOnboardingStatus.Success)
            Response.Headers.CacheControl = "no-store";

        return this.ToActionResult(result);
    }

    [HttpPost("{id:long}/decision")]
    public async Task<IActionResult> Decision(long id, [FromBody] OnboardingDecision input)
    {
        if (!IsFullAdmin) return Forbid();
        return this.ToActionResult(await onboarding.DecideAsync(currentUser.CurrentUser.UserId, id, input));
    }
}
