using Api.Http;
using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Services.ReserveCompleteSrv.Dto;
using Application.Services.ReserveCompleteSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Application.Services.ReserveCompleteSrv;

namespace Api.Areas.Provider.Controllers
{
    /// <summary>Private optional invoice and explicitly confirmed metadata. Saving does not complete a reservation.</summary>
    [Area("Provider")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class ReserveInvoiceController : ControllerBase
    {
        private readonly IReserveInvoiceService _service;
        private readonly ICurrentUserHelper _currentUser;

        public ReserveInvoiceController(IReserveInvoiceService service, ICurrentUserHelper currentUser)
        {
            _service = service;
            _currentUser = currentUser;
        }

        private ReserveInvoiceActor Actor => new(_currentUser.CurrentUser?.UserId ?? 0,
            _currentUser.CurrentUser?.RoleEnum == RoleEnum.Admin.ToString());

        [HttpGet("{kind}/{reserveId:long}/metadata")]
        public async Task<IActionResult> Metadata(string kind, long reserveId, CancellationToken cancellationToken) =>
            this.ToActionResult(await _service.MetadataAsync(kind, reserveId, Actor, cancellationToken));

        [HttpGet("{kind}/{reserveId:long}")]
        public async Task<IActionResult> Get(string kind, long reserveId, CancellationToken cancellationToken) =>
            this.ToActionResult(await _service.ReadAsync(kind, reserveId, Actor, cancellationToken));

        [HttpPost("{kind}/{reserveId:long}")]
        [RequestSizeLimit(10 * 1024 * 1024)]
        public async Task<IActionResult> Upload(string kind, long reserveId, CancellationToken cancellationToken,
            [FromForm] IFormFile? image = null, [FromForm] IFormFile? file = null) =>
            this.ToActionResult(await _service.UploadAsync(kind, reserveId, Actor,
                UploadedFileRequest.FromFormFile(image), UploadedFileRequest.FromFormFile(file), cancellationToken));

        [HttpPut("{kind}/{reserveId:long}/financials")]
        public async Task<IActionResult> ConfirmFinancials(string kind, long reserveId,
            [FromBody] ReserveInvoiceFinancialConfirm? request, CancellationToken cancellationToken) =>
            this.ToActionResult(await _service.ConfirmFinancialsAsync(kind, reserveId, Actor, request, cancellationToken));

        [HttpDelete("{kind}/{reserveId:long}")]
        public async Task<IActionResult> Delete(string kind, long reserveId, CancellationToken cancellationToken) =>
            this.ToActionResult(await _service.DeleteAsync(kind, reserveId, Actor, cancellationToken));
    }
}
