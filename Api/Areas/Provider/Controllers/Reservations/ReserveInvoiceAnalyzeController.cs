using Api.Http;
using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Services.ReserveCompleteSrv.Dto;
using Application.Services.ReserveCompleteSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Areas.Provider.Controllers
{
    /// <summary>Image/XLSX analysis produces suggestions only. It never applies packages, money or completion.</summary>
    [Area("Provider")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class ReserveInvoiceAnalyzeController : ControllerBase
    {
        private readonly IReserveInvoiceAnalysisService _service;
        private readonly ICurrentUserHelper _currentUser;

        public ReserveInvoiceAnalyzeController(IReserveInvoiceAnalysisService service, ICurrentUserHelper currentUser)
        {
            _service = service;
            _currentUser = currentUser;
        }

        private ReserveInvoiceActor Actor => new(_currentUser.CurrentUser?.UserId ?? 0,
            _currentUser.CurrentUser?.RoleEnum == RoleEnum.Admin.ToString());

        [HttpPost("{kind}/{reserveId:long}")]
        [EnableRateLimiting("AiProductMatch")]
        [RequestSizeLimit(10 * 1024 * 1024)]
        public async Task<IActionResult> Analyze(string kind, long reserveId, CancellationToken cancellationToken,
            [FromForm] IFormFile? image = null, [FromForm] string currency = "IRT", [FromForm] IFormFile? file = null,
            [FromForm] long? invoiceId = null, [FromForm] string? contentSha256 = null) =>
            this.ToActionResult(await _service.AnalyzeAsync(kind, reserveId, Actor,
                UploadedFileRequest.FromFormFile(image), currency, UploadedFileRequest.FromFormFile(file),
                invoiceId, contentSha256, cancellationToken));
    }
}
