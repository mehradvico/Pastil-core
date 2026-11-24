using Application.Common.Interface;
using Application.Services.MarketingSrv.Workflows;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Areas.Admin.Controllers
{
    [Area("Admin"), Route("api/[area]/[controller]"), ApiController, Authorize]
    public class NotificationCampaignController : ControllerBase
    {
        private readonly INotificationWorkflowService _service;
        private readonly ICurrentUserHelper _current;
        public NotificationCampaignController(INotificationWorkflowService service, ICurrentUserHelper current) { _service = service; _current = current; }
        [HttpGet]
        public async Task<IActionResult> Get(CancellationToken ct) => Ok(await _service.CampaignsAsync(_current.CurrentUser.UserId, ct));
        [HttpPost]
        public async Task<IActionResult> Post(CampaignInput input, CancellationToken ct) => Ok(await _service.CreateCampaignAsync(input, _current.CurrentUser.UserId, ct));
        [HttpPut("{id:long}/active")]
        public async Task<IActionResult> Active(long id, [FromBody] CampaignActivationInput input, CancellationToken ct)
            => input?.Active == null ? Ok(new Application.Common.Dto.Result.BaseResultDto(false, "وضعیت فعال‌سازی را مشخص کنید."))
                : Ok(await _service.SetCampaignActiveAsync(id, input.Active.Value, _current.CurrentUser.UserId, ct));
    }
}
