using Application.Services.AgencySrvs.AgencySrv.Dto;
using Application.Services.AgencySrvs.AgencySrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[Route("api/[controller]")]
[ApiController]
[AllowAnonymous]
public sealed class ProviderShowcaseController(IAgencyService agencies) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<AgencyShowcaseVDto>> Get(int pageSize = 30, CancellationToken cancellationToken = default)
        => agencies.GetShowcaseAsync(pageSize, cancellationToken);
}
