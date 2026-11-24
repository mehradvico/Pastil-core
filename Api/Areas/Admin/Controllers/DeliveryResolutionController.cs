using Application.Common.Interface;
using Application.Services.MarketingSrv.Workflows;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Areas.Admin.Controllers
{
    [Area("Admin"), Route("api/[area]/[controller]"), ApiController, Authorize]
    public class DeliveryResolutionController : ControllerBase
    {
        private readonly INotificationWorkflowService _service;
        private readonly ICurrentUserHelper _current;
        public DeliveryResolutionController(INotificationWorkflowService service, ICurrentUserHelper current) { _service = service; _current = current; }
        [HttpGet("{orderId}")]
        public async Task<IActionResult> Get(string orderId, CancellationToken ct) => Ok(await _service.DeliveryResolutionAsync(orderId, _current.CurrentUser.UserId, ct));
        [HttpPut("{orderId}")]
        public async Task<IActionResult> Put(string orderId, DeliveryResolutionInput input, CancellationToken ct) => Ok(await _service.ResolveDeliveryAsync(orderId, input, _current.CurrentUser.UserId, ct));
    }
}
