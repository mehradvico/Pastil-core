using Application.Common.Interface;
using Application.Services.MarketingSrv.Workflows;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Areas.EndUser.Controllers
{
    [Area("EndUser"), Route("api/[area]/[controller]"), ApiController, Authorize]
    public class NotificationWorkflowController : ControllerBase
    {
        private readonly INotificationWorkflowService _service;
        private readonly ICurrentUserHelper _current;
        public NotificationWorkflowController(INotificationWorkflowService service, ICurrentUserHelper current) { _service = service; _current = current; }
        [HttpGet("coach/{reserveId:long}/sessions")]
        public async Task<IActionResult> Sessions(long reserveId, CancellationToken ct) => Ok(await _service.SessionsAsync(reserveId, _current.CurrentUser.UserId, ct));
        [HttpGet("pansion/{reserveId:long}/events")]
        public async Task<IActionResult> StayEvents(long reserveId, CancellationToken ct) => Ok(await _service.StayEventsAsync(reserveId, _current.CurrentUser.UserId, ct));
        [HttpGet("order/{orderId}/resolution")]
        public async Task<IActionResult> Resolution(string orderId, CancellationToken ct) => Ok(await _service.DeliveryResolutionAsync(orderId, _current.CurrentUser.UserId, ct));
        [HttpGet("stays")]
        public async Task<IActionResult> StayFeed(CancellationToken ct) => Ok(await _service.MyStayFeedAsync(_current.CurrentUser.UserId, ct));
    }
}
