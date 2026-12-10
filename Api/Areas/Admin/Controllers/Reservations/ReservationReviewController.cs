using Application.Common.Interface;
using Application.Services.ReservationReviewSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Application.Services.ReserveCompleteSrv;

namespace Api.Areas.Admin.Controllers
{
    [Area("Admin"), Route("api/[area]/[controller]"), ApiController, Authorize(Policy = global::Api.Authorization.PolicyNames.AdminOnly)]
    public class ReservationReviewController : ControllerBase
    {
        private readonly ReservationRefundService _service;
        private readonly ICurrentUserHelper _current;
        public ReservationReviewController(ReservationRefundService service, ICurrentUserHelper current)
        { _service = service; _current = current; }
        [HttpGet("{kind}/{id:long}")]
        public async Task<IActionResult> Get(string kind, long id, CancellationToken ct) => Ok(await _service.ReviewAsync(kind, id, ct));
        [HttpGet("{kind}/{id:long}/PackageCatalog")]
        public async Task<IActionResult> PackageCatalog(string kind, long id, CancellationToken ct) =>
            Ok(await _service.PackageCatalogAsync(kind, id, ct));
        [HttpGet("{kind}/{id:long}/Invoice")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Invoice(string kind, long id, CancellationToken ct, [FromQuery] long? invoiceId = null)
        {
            var invoice = await _service.FindInvoiceAsync(kind, id, ct, invoiceId);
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
