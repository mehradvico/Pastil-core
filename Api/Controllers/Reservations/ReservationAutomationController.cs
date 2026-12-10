using Application.Common.Interface;
using Application.Services.ReservationAutomationSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [Route("api/[controller]"), ApiController, Authorize]
    public class ReservationAutomationController : ControllerBase
    {
        private readonly ReservationAutomationActions _actions;
        private readonly ICurrentUserHelper _current;
        public ReservationAutomationController(ReservationAutomationActions actions, ICurrentUserHelper current)
        { _actions = actions; _current = current; }

        [HttpGet("{kind}/{id:long}/State")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> State(string kind, long id, CancellationToken ct)
        {
            var actor = _current.CurrentUser.ActorUserId ?? _current.CurrentUser.UserId;
            var result = await _actions.StateAsync(kind, id, actor, ct);
            return StatusCode(result.Status, result.Value);
        }

        [HttpPost("{kind}/{id:long}/Action")]
        public async Task<IActionResult> Action(string kind, long id, ReservationAutomationActionInput input, CancellationToken ct)
        {
            var actor = _current.CurrentUser.ActorUserId ?? _current.CurrentUser.UserId;
            var result = await _actions.ActAsync(kind, id, input?.Action, actor, ct, input?.ExpectedFinalAmount, input?.Reason);
            return StatusCode(result.Status, result.Value);
        }
    }
}
