using Application.Common.Interface;
using Application.Common.Security;
using Application.Common.Helpers;
using Application.Services.ReservationAutomationSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;

namespace Api.Areas.Admin.Controllers
{
    [Area("Admin"), Route("api/[area]/[controller]"), ApiController]
    [Authorize(Policy = global::Api.Authorization.PolicyNames.AdminOnly)]
    public class ReservationAutomationController : ControllerBase
    {
        private readonly IDataBaseContext _db;
        private readonly ReservationAutomationActions _actions;
        private readonly ICurrentUserHelper _current;
        public ReservationAutomationController(IDataBaseContext db, ReservationAutomationActions actions, ICurrentUserHelper current)
        { _db = db; _actions = actions; _current = current; }

        [HttpGet("settings")]
        public async Task<IActionResult> Settings(CancellationToken ct) =>
            Ok(await _db.ReservationAutomationSettings.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync(ct));

        [HttpPut("settings")]
        [Authorize(Policy = global::Api.Authorization.PolicyNames.SuperAdminOnly)]
        public async Task<IActionResult> Settings(ReservationAutomationSettingsInput input, CancellationToken ct)
        {
            var result = await _actions.SettingsAsync(input, ct);
            return StatusCode(result.Status, result.Value);
        }

        [HttpGet("rules")]
        public async Task<IActionResult> Rules([FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
        {
            page = Math.Clamp(page, 1, 10000);
            pageSize = Math.Clamp(pageSize, 1, 100);
            return Ok(await _db.ReservationAutomationRules.AsNoTracking().OrderBy(r => r.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct));
        }

        [HttpGet("cases")]
        public async Task<IActionResult> Cases([FromQuery] bool closed = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, [FromQuery] long? caseId = null, CancellationToken ct = default)
        {
            page = Math.Clamp(page, 1, 10000);
            pageSize = Math.Clamp(pageSize, 1, 100);
            var actor = _current.CurrentUser.ActorUserId ?? _current.CurrentUser.UserId;
            var query = _db.ReservationAutomationCases.AsNoTracking().Where(c => caseId.HasValue ? c.Id == caseId.Value : closed ? c.ClosedAt != null : c.ClosedAt == null);
            query = query.Where(c => !c.Scenario.StartsWith("notice."));
            query = query.Where(c => c.Scenario == "provider_decline" || c.Scenario == "cancel_review" ||
                c.Scenario == "refund" || c.Scenario == "dispute" ||
                _db.ReservationAutomationDeliveries.Any(d => d.CaseId == c.Id && d.Stage >= 2));
            if (!SuperAdminIdentity.IsVerified(HttpContext))
                query = query.Where(c => c.PrimaryAdminId == actor || c.BackupAdminId == actor);
            var references = ReservationPublicCode.Query(_db);
            return Ok(await query.OrderByDescending(c => c.Id).Skip((page - 1) * pageSize).Take(pageSize)
                .Select(c => new
                {
                    c.Id, c.Kind, c.ReserveId, c.Revision, c.Scenario, c.AnchorAt, c.LastSeenAt,
                    c.ClosedAt, c.AcknowledgedAt, c.PrimaryAdminId, c.BackupAdminId,
                    ReserveCode = references.Where(r => r.Kind == c.Kind && r.Id == c.ReserveId).Select(r => r.Code).FirstOrDefault()
                }).ToListAsync(ct));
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
