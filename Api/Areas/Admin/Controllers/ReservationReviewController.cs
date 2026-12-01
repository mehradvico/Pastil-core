using Application.Common.Interface;
using Application.Services.ReservationReviewSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Application.Common.Dto.Result;
using Application.Services.ReserveCompleteSrv;
using Persistence.Interface;
using Microsoft.EntityFrameworkCore;

namespace Api.Areas.Admin.Controllers
{
    [Area("Admin"), Route("api/[area]/[controller]"), ApiController, Authorize(Policy = global::Api.Authorization.PolicyNames.AdminOnly)]
    public class ReservationReviewController : ControllerBase
    {
        private readonly ReservationRefundService _service;
        private readonly ICurrentUserHelper _current;
        private readonly IDataBaseContext _context;
        public ReservationReviewController(ReservationRefundService service, ICurrentUserHelper current, IDataBaseContext context)
        { _service = service; _current = current; _context = context; }
        [HttpGet("{kind}/{id:long}")]
        public async Task<IActionResult> Get(string kind, long id, CancellationToken ct) => Ok(await _service.ReviewAsync(kind, id, ct));
        [HttpGet("{kind}/{id:long}/PackageCatalog")]
        public async Task<IActionResult> PackageCatalog(string kind, long id, CancellationToken ct)
        {
            if (!await _service.ExistsAsync(kind, id, ct)) return Ok(new BaseResultDto<object>(false, Resource.Notification.NothingFound, null));
            return Ok(new BaseResultDto<object>(true, await ReserveInvoiceCatalog.LoadAsync(_context, kind, id, ct)));
        }
        [HttpGet("{kind}/{id:long}/Invoice")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Invoice(string kind, long id, CancellationToken ct)
        {
            if (!ReservationRefundService.ValidKind(kind) || !await _service.ExistsAsync(kind, id, ct)) return NotFound();
            var invoice = await _context.ReserveInvoices.AsNoTracking()
                .FirstOrDefaultAsync(i => i.Kind == kind && i.ReserveId == id, ct);
            if (invoice == null) return NotFound();
            if (invoice.ContentType == ReserveInvoiceFileRules.XlsxType)
                return File(invoice.Content, invoice.ContentType, invoice.FileName);
            if (invoice.ContentType is not ("image/png" or "image/jpeg" or "image/webp"))
                return StatusCode(StatusCodes.Status415UnsupportedMediaType);
            return File(invoice.Content, invoice.ContentType);
        }
        [HttpPost("{kind}/{id:long}/ExtendDeadline")]
        public async Task<IActionResult> ExtendDeadline(string kind, long id, ReservationDeadlineExtensionDto dto, CancellationToken ct) =>
            Ok(await _service.ExtendDeadlineAsync(kind, id, dto, _current.CurrentUser.UserId, ct));
        [HttpPost("Refund/{requestId:long}/Approve")]
        public async Task<IActionResult> Approve(long requestId, ReservationRefundDecisionDto dto, CancellationToken ct) =>
            Ok(await _service.DecideAsync(requestId, _current.CurrentUser.UserId, true, dto?.Note, ct));
        [HttpPost("Refund/{requestId:long}/Reject")]
        public async Task<IActionResult> Reject(long requestId, ReservationRefundDecisionDto dto, CancellationToken ct) =>
            Ok(await _service.DecideAsync(requestId, _current.CurrentUser.UserId, false, dto?.Note, ct));
    }
}
