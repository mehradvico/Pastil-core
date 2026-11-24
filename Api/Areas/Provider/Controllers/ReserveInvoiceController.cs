using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Services.ReserveCompleteSrv;
using Entities.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System.Text.Json;

namespace Api.Areas.Provider.Controllers
{
    /// <summary>Private optional invoice and explicitly confirmed metadata. Saving does not complete a reservation.</summary>
    [Area("Provider")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class ReserveInvoiceController : ControllerBase
    {
        private readonly IDataBaseContext _context;
        private readonly ICurrentUserHelper _currentUser;
        public ReserveInvoiceController(IDataBaseContext context, ICurrentUserHelper currentUser)
        { _context = context; _currentUser = currentUser; }

        [HttpGet("{kind}/{reserveId:long}/metadata")]
        public async Task<IActionResult> Metadata(string kind, long reserveId, CancellationToken cancellationToken)
        {
            var access = await AccessAsync(kind, reserveId, cancellationToken);
            if (!access.Exists) return NotFound();
            if (!access.CanRead) return Forbid();
            var row = await _context.ReserveInvoices.AsNoTracking()
                .FirstOrDefaultAsync(i => i.Kind == kind && i.ReserveId == reserveId, cancellationToken);
            return Ok(new BaseResultDto<object>(true, row == null ? null : View(row)));
        }

        [HttpGet("{kind}/{reserveId:long}")]
        public async Task<IActionResult> Get(string kind, long reserveId, CancellationToken cancellationToken)
        {
            var access = await AccessAsync(kind, reserveId, cancellationToken);
            if (!access.Exists) return NotFound();
            if (!access.CanRead) return Forbid();
            var row = await _context.ReserveInvoices.AsNoTracking()
                .FirstOrDefaultAsync(i => i.Kind == kind && i.ReserveId == reserveId, cancellationToken);
            if (row == null) return NotFound();
            return row.ContentType == ReserveInvoiceFileRules.XlsxType
                ? File(row.Content, row.ContentType, row.FileName) : File(row.Content, row.ContentType);
        }

        [HttpPost("{kind}/{reserveId:long}")]
        [RequestSizeLimit(10 * 1024 * 1024)]
        public async Task<IActionResult> Upload(string kind, long reserveId, CancellationToken cancellationToken,
            [FromForm] IFormFile? image = null, [FromForm] IFormFile? file = null)
        {
            await using var transaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
            await _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{reserveId}", cancellationToken: cancellationToken);
            var access = await AccessAsync(kind, reserveId, cancellationToken);
            if (!access.Exists) return NotFound();
            if (!access.CanEdit) return Forbid();
            if (image != null && file != null) return BadRequest(new { isSuccess = false, errorCode = "INVOICE_SINGLE_FILE_REQUIRED" });
            var upload = file ?? image;
            if (upload == null || upload.Length <= 0 || upload.Length > 8 * 1024 * 1024)
                return Invalid(new InvoiceDataException("INVOICE_FILE_SIZE_INVALID", "فایل فاکتور باید حداکثر ۸ مگابایت باشد."));
            using var memory = new MemoryStream();
            await using (var input = upload.OpenReadStream()) await input.CopyToAsync(memory, cancellationToken);
            var bytes = memory.ToArray();
            string mime;
            try { mime = ReserveInvoiceFileRules.Detect(bytes, upload.FileName); }
            catch (InvoiceDataException ex) { return Invalid(ex); }
            var row = await _context.ReserveInvoices.AsTracking().FirstOrDefaultAsync(
                i => i.Kind == kind && i.ReserveId == reserveId, cancellationToken);
            if (row == null)
            {
                row = new ReserveInvoice { Kind = kind, ReserveId = reserveId };
                await _context.ReserveInvoices.AddAsync(row, cancellationToken);
            }
            row.Content = bytes;
            row.ContentType = mime;
            var name = Path.GetFileName(upload.FileName ?? "invoice");
            row.FileName = name[..Math.Min(255, name.Length)];
            row.UploadedByUserId = _currentUser.CurrentUser.UserId;
            row.CreatedAt = DateTime.UtcNow;
            row.InvoiceCurrency = null;
            row.Subtotal = row.TaxAmount = row.TaxPercent = row.DiscountAmount = row.FinalAmount = null;
            row.LineItemsJson = null;
            row.FinancialsConfirmedAt = null;
            row.FinancialsConfirmedByUserId = null;
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new BaseResultDto<object>(true, View(row)));
        }

        [HttpPut("{kind}/{reserveId:long}/financials")]
        public async Task<IActionResult> ConfirmFinancials(string kind, long reserveId,
            [FromBody] ReserveInvoiceFinancialConfirm? request, CancellationToken cancellationToken)
        {
            await using var transaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
            await _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{reserveId}", cancellationToken: cancellationToken);
            var access = await AccessAsync(kind, reserveId, cancellationToken);
            if (!access.Exists) return NotFound();
            if (!access.CanEdit) return Forbid();
            if (request?.Confirmed != true) return BadRequest(new { isSuccess = false, errorCode = "INVOICE_CONFIRMATION_REQUIRED" });
            var row = await _context.ReserveInvoices.AsTracking().FirstOrDefaultAsync(
                i => i.Kind == kind && i.ReserveId == reserveId, cancellationToken);
            if (row == null) return NotFound(new { isSuccess = false, errorCode = "INVOICE_FILE_REQUIRED" });
            if (request.InvoiceId != row.Id || !string.Equals(request.ContentSha256, ReserveInvoiceFileRules.ContentSha256(row.Content), StringComparison.OrdinalIgnoreCase))
                return Conflict(new { isSuccess = false, errorCode = "INVOICE_FILE_CHANGED", message = "فاکتور تغییر کرده است؛ اطلاعات آن را دوباره بررسی کنید." });
            ReserveInvoiceFinancials financials;
            try { financials = ReserveInvoiceFinancialRules.Normalize(request.Financials); }
            catch (InvoiceDataException ex) { return Invalid(ex); }
            if (!financials.FinalAmount.HasValue) return BadRequest(new { isSuccess = false, errorCode = "INVOICE_FINAL_AMOUNT_REQUIRED" });
            var proposedIds = financials.Items.Where(i => i.MatchedPackageId.HasValue)
                .Select(i => i.MatchedPackageId.Value).Distinct().ToArray();
            var allowed = (await ReserveInvoiceCatalog.LoadAsync(_context, kind, reserveId, cancellationToken, proposedIds))
                .Select(p => p.Id).ToHashSet();
            if (financials.Items.Any(i => i.MatchedPackageId.HasValue && !allowed.Contains(i.MatchedPackageId.Value)))
                return BadRequest(new { isSuccess = false, errorCode = "INVOICE_PACKAGE_INVALID" });
            row.InvoiceCurrency = financials.InvoiceCurrency;
            row.Subtotal = financials.Subtotal;
            row.TaxAmount = financials.TaxAmount;
            row.TaxPercent = financials.TaxPercent;
            row.DiscountAmount = financials.DiscountAmount;
            row.FinalAmount = financials.FinalAmount;
            row.LineItemsJson = JsonSerializer.Serialize(financials.Items, ReserveInvoiceFinancialRules.JsonOptions);
            row.FinancialsConfirmedAt = DateTime.UtcNow;
            row.FinancialsConfirmedByUserId = _currentUser.CurrentUser.UserId;
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new BaseResultDto<object>(true, View(row)));
        }

        [HttpDelete("{kind}/{reserveId:long}")]
        public async Task<IActionResult> Delete(string kind, long reserveId, CancellationToken cancellationToken)
        {
            await using var transaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
            await _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{reserveId}", cancellationToken: cancellationToken);
            var access = await AccessAsync(kind, reserveId, cancellationToken);
            if (!access.Exists) return NotFound();
            if (!access.CanEdit) return Forbid();
            await _context.ReserveInvoices.Where(i => i.Kind == kind && i.ReserveId == reserveId).ExecuteDeleteAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new BaseResultDto(true, Resource.Notification.Success));
        }

        private object View(ReserveInvoice row) => new
        {
            row.Id, row.FileName, row.ContentType, row.CreatedAt, Size = row.Content.Length, ContentSha256 = ReserveInvoiceFileRules.ContentSha256(row.Content),
            Currency = "IRT", AmountsCurrency = "IRT", row.InvoiceCurrency, row.Subtotal, row.TaxAmount, row.TaxPercent,
            row.DiscountAmount, row.FinalAmount,
            Items = string.IsNullOrWhiteSpace(row.LineItemsJson) ? new List<ReserveInvoiceLine>()
                : JsonSerializer.Deserialize<List<ReserveInvoiceLine>>(row.LineItemsJson, ReserveInvoiceFinancialRules.JsonOptions),
            row.FinancialsConfirmedAt, row.FinancialsConfirmedByUserId
        };

        private BadRequestObjectResult Invalid(InvoiceDataException ex) => BadRequest(new { isSuccess = false, errorCode = ex.Code, message = ex.Message });
        private Task<(bool Exists, bool CanRead, bool CanEdit)> AccessAsync(string kind, long reserveId, CancellationToken ct) =>
            ReserveInvoiceAccess.CheckAsync(_context, kind, reserveId, _currentUser.CurrentUser?.UserId ?? 0,
                _currentUser.CurrentUser?.RoleEnum == RoleEnum.Admin.ToString(), ct);
    }
}
