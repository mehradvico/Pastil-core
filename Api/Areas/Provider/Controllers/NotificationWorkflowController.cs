using Application.Common.Interface;
using Application.Services.MarketingSrv.Workflows;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Areas.Provider.Controllers
{
    [Area("Provider"), Route("api/[area]/[controller]"), ApiController, Authorize]
    public class NotificationWorkflowController : ControllerBase
    {
        private readonly INotificationWorkflowService _service;
        private readonly ICurrentUserHelper _current;
        public NotificationWorkflowController(INotificationWorkflowService service, ICurrentUserHelper current) { _service = service; _current = current; }

        [HttpGet("coach/{reserveId:long}/sessions")]
        public async Task<IActionResult> Sessions(long reserveId, CancellationToken ct) => Ok(await _service.SessionsAsync(reserveId, _current.CurrentUser.UserId, ct));
        [HttpPut("coach/{reserveId:long}/sessions")]
        public async Task<IActionResult> SaveSession(long reserveId, TrainingSessionInput input, CancellationToken ct) => Ok(await _service.SaveSessionAsync(reserveId, input, _current.CurrentUser.UserId, ct));
        [HttpGet("pansion/{reserveId:long}/events")]
        public async Task<IActionResult> StayEvents(long reserveId, CancellationToken ct) => Ok(await _service.StayEventsAsync(reserveId, _current.CurrentUser.UserId, ct));
        [HttpPut("pansion/{reserveId:long}/events")]
        public async Task<IActionResult> SaveStayEvent(long reserveId, StayEventInput input, CancellationToken ct) => Ok(await _service.SaveStayEventAsync(reserveId, input, _current.CurrentUser.UserId, ct));
    }
}
