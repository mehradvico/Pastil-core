using Api.Http;
using Application.Common.Interface;
using Application.Services.ProviderSrvs.ProviderOnboardingSrv.Dto;
using Application.Services.ProviderSrvs.ProviderOnboardingSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.EndUser.Controllers;

[Area("EndUser")]
[Route("api/[area]/[controller]")]
[ApiController]
[Authorize]
public class ProviderOnboardingController(IProviderOnboardingService onboarding, ICurrentUserHelper currentUser) : ControllerBase
{
    private long UserId => currentUser.CurrentUser.UserId;

    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await onboarding.ListAsync(UserId));

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id)
    {
        Response.Headers.CacheControl = "no-store";
        return this.ToActionResult(await onboarding.FindAsync(UserId, id));
    }

    [HttpPost]
    public async Task<IActionResult> Post([FromBody] ApplicationInput input) =>
        this.ToActionResult(await onboarding.CreateAsync(UserId, input));

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Put(long id, [FromBody] ApplicationInput input) =>
        this.ToActionResult(await onboarding.EditAsync(UserId, id, input));

    [HttpPost("{id:long}/documents")]
    [RequestSizeLimit(3_000_000)]
    public async Task<IActionResult> Upload(long id, [FromForm] string kind, [FromForm] IFormFile file) =>
        this.ToActionResult(await onboarding.UploadAsync(UserId, id, kind, UploadedFileRequest.FromFormFile(file)));

    [HttpPost("{id:long}/submit")]
    public async Task<IActionResult> Submit(long id, [FromBody] SubmissionConfirmation input) =>
        this.ToActionResult(await onboarding.SubmitAsync(UserId, id, input));
}
