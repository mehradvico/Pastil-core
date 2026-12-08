using Application.Common.Interface;
using Application.Common.Security;
using Application.Services.ReservationAutomationSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Application.Services.ReservationAutomationSrv.Iface;

namespace Api.Areas.Admin.Controllers
{
    [Area("Admin"), Route("api/[area]/[controller]"), ApiController]
    [Authorize(Policy = global::Api.Authorization.PolicyNames.AdminOnly)]
    public class ReservationAutomationController : ControllerBase
    {
        private readonly IReservationAutomationQueries _queries;
        private readonly ReservationAutomationActions _actions;
        private readonly ICurrentUserHelper _current;
        public ReservationAutomationController(IReservationAutomationQueries queries, ReservationAutomationActions actions, ICurrentUserHelper current)
        { _queries = queries; _actions = actions; _current = current; }

        [HttpGet("settings")]
        public async Task<IActionResult> Settings(CancellationToken ct) =>
            Ok(await _queries.SettingsAsync(ct));

        [HttpPut("settings")]
        [Authorize(Policy = global::Api.Authorization.PolicyNames.SuperAdminOnly)]
        public async Task<IActionResult> Settings(ReservationAutomationSettingsInput input, CancellationToken ct)
        {
            var result = await _actions.SettingsAsync(input, ct);
            return StatusCode(result.Status, result.Value);
        }

        [HttpGet("rules")]
        public async Task<IActionResult> Rules([FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default) =>
            Ok(await _queries.RulesAsync(page, pageSize, ct));

        [HttpGet("cases")]
        public async Task<IActionResult> Cases([FromQuery] bool closed = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] long? caseId = null, CancellationToken ct = default)
        {
            var actor = _current.CurrentUser.ActorUserId ?? _current.CurrentUser.UserId;
            return Ok(await _queries.CasesAsync(closed, page, pageSize, caseId, actor, SuperAdminIdentity.IsVerified(HttpContext), ct));
        }

        [HttpPut("rules/{id:long}")]
        [Authorize(Policy = global::Api.Authorization.PolicyNames.SuperAdminOnly)]
        public async Task<IActionResult> Rule(long id, ReservationAutomationRuleInput input, CancellationToken ct)
        {
            var result = await _actions.RuleAsync(id, input, ct);
            return StatusCode(result.Status, result.Value);
        }

        [HttpPost("case/{id:long}/ack")]
        public Task<IActionResult> Acknowledge(long id, CancellationToken ct) => UpdateCase(id, false, ct);

        [HttpPost("case/{id:long}/resolve")]
        public Task<IActionResult> Resolve(long id, CancellationToken ct) => UpdateCase(id, true, ct);

        private async Task<IActionResult> UpdateCase(long id, bool resolve, CancellationToken ct)
        {
            var actor = _current.CurrentUser.ActorUserId ?? _current.CurrentUser.UserId;
            var result = await _actions.CaseAsync(id, actor, SuperAdminIdentity.IsVerified(HttpContext), resolve, ct);
            return StatusCode(result.Status, result.Value);
        }
    }
}
