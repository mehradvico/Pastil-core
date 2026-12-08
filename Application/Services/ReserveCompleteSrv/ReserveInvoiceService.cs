using Application.Common.Dto.Result;
using Application.Common.Dto.Input;
using Application.Common.Interface;
using Application.Services.ReserveCompleteSrv.Dto;
using Application.Services.ReserveCompleteSrv.Iface;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReserveCompleteSrv;

#nullable enable

public sealed class ReserveInvoiceService(IDataBaseContext _context) : IReserveInvoiceService
{
    public async Task<ReserveInvoiceResult> MetadataAsync(string kind, long reserveId, ReserveInvoiceActor actor, CancellationToken cancellationToken)
    {
        var access = await ReserveInvoiceAccess.CheckAsync(_context, kind, reserveId, actor.UserId, actor.IsAdmin, cancellationToken);
        if (!access.Exists) return new(ReserveInvoiceStatus.Missing);
        if (!access.CanRead) return new(ReserveInvoiceStatus.Forbidden);
        var row = await _context.ReserveInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Kind == kind && i.ReserveId == reserveId, cancellationToken);
        return new(ReserveInvoiceStatus.Success, new BaseResultDto<object>(true, row == null ? null : View(row)));
    }

    public async Task<ReserveInvoiceResult> ReadAsync(string kind, long reserveId, ReserveInvoiceActor actor, CancellationToken cancellationToken)
    {
        var access = await ReserveInvoiceAccess.CheckAsync(_context, kind, reserveId, actor.UserId, actor.IsAdmin, cancellationToken);
        if (!access.Exists) return new(ReserveInvoiceStatus.Missing);
        if (!access.CanRead) return new(ReserveInvoiceStatus.Forbidden);
        var row = await _context.ReserveInvoices.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Kind == kind && i.ReserveId == reserveId, cancellationToken);
        if (row == null) return new(ReserveInvoiceStatus.Missing);
        var downloadName = row.ContentType == ReserveInvoiceFileRules.XlsxType ? row.FileName : null;
        return new(ReserveInvoiceStatus.Success, new ReserveInvoiceDownload(row.Content, row.ContentType, downloadName));
    }

    public async Task<ReserveInvoiceResult> UploadAsync(string kind, long reserveId, ReserveInvoiceActor actor, UploadedFile? image, UploadedFile? file, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        await _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{reserveId}", cancellationToken: cancellationToken);
        var access = await ReserveInvoiceAccess.CheckAsync(_context, kind, reserveId, actor.UserId, actor.IsAdmin, cancellationToken);
        if (!access.Exists) return new(ReserveInvoiceStatus.Missing);
        if (!access.CanEdit) return new(ReserveInvoiceStatus.Forbidden);
        if (image != null && file != null) return new(ReserveInvoiceStatus.Invalid, new { isSuccess = false, errorCode = "INVOICE_SINGLE_FILE_REQUIRED" });
        var upload = file ?? image;
        if (upload == null || upload.Length <= 0 || upload.Length > 8 * 1024 * 1024)
            return ReserveInvoiceResult.Invalid(new InvoiceDataException("INVOICE_FILE_SIZE_INVALID", "فایل فاکتور باید حداکثر ۸ مگابایت باشد."));
        using var memory = new MemoryStream();
        await using (var input = upload.OpenReadStream()) await input.CopyToAsync(memory, cancellationToken);
        var bytes = memory.ToArray();
        string mime;
        try { mime = ReserveInvoiceFileRules.Detect(bytes, upload.FileName); }
        catch (InvoiceDataException ex) { return ReserveInvoiceResult.Invalid(ex); }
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
        row.UploadedByUserId = actor.UserId;
        row.CreatedAt = DateTime.UtcNow;
        row.InvoiceCurrency = null;
        row.Subtotal = row.TaxAmount = row.TaxPercent = row.DiscountAmount = row.FinalAmount = null;
        row.LineItemsJson = null;
        row.FinancialsConfirmedAt = null;
        row.FinancialsConfirmedByUserId = null;
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(ReserveInvoiceStatus.Success, new BaseResultDto<object>(true, View(row)));
    }

    public async Task<ReserveInvoiceResult> ConfirmFinancialsAsync(string kind, long reserveId, ReserveInvoiceActor actor, ReserveInvoiceFinancialConfirm? request, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        await _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{reserveId}", cancellationToken: cancellationToken);
        var access = await ReserveInvoiceAccess.CheckAsync(_context, kind, reserveId, actor.UserId, actor.IsAdmin, cancellationToken);
        if (!access.Exists) return new(ReserveInvoiceStatus.Missing);
        if (!access.CanEdit) return new(ReserveInvoiceStatus.Forbidden);
        if (request?.Confirmed != true) return new(ReserveInvoiceStatus.Invalid, new { isSuccess = false, errorCode = "INVOICE_CONFIRMATION_REQUIRED" });
        var row = await _context.ReserveInvoices.AsTracking().FirstOrDefaultAsync(
            i => i.Kind == kind && i.ReserveId == reserveId, cancellationToken);
        if (row == null) return new(ReserveInvoiceStatus.Missing, new { isSuccess = false, errorCode = "INVOICE_FILE_REQUIRED" });
        if (request.InvoiceId != row.Id || !string.Equals(request.ContentSha256, ReserveInvoiceFileRules.ContentSha256(row.Content), StringComparison.OrdinalIgnoreCase))
            return new(ReserveInvoiceStatus.Changed, new { isSuccess = false, errorCode = "INVOICE_FILE_CHANGED", message = "فاکتور تغییر کرده است؛ اطلاعات آن را دوباره بررسی کنید." });
        ReserveInvoiceFinancials financials;
        try { financials = ReserveInvoiceFinancialRules.Normalize(request.Financials); }
        catch (InvoiceDataException ex) { return ReserveInvoiceResult.Invalid(ex); }
        if (!financials.FinalAmount.HasValue) return new(ReserveInvoiceStatus.Invalid, new { isSuccess = false, errorCode = "INVOICE_FINAL_AMOUNT_REQUIRED" });
        var proposedIds = financials.Items.Where(i => i.MatchedPackageId.HasValue)
            .Select(i => i.MatchedPackageId.Value).Distinct().ToArray();
        var allowed = (await ReserveInvoiceCatalog.LoadAsync(_context, kind, reserveId, cancellationToken, proposedIds))
            .Select(p => p.Id).ToHashSet();
        if (financials.Items.Any(i => i.MatchedPackageId.HasValue && !allowed.Contains(i.MatchedPackageId.Value)))
            return new(ReserveInvoiceStatus.Invalid, new { isSuccess = false, errorCode = "INVOICE_PACKAGE_INVALID" });
        row.InvoiceCurrency = financials.InvoiceCurrency;
        row.Subtotal = financials.Subtotal;
        row.TaxAmount = financials.TaxAmount;
        row.TaxPercent = financials.TaxPercent;
        row.DiscountAmount = financials.DiscountAmount;
        row.FinalAmount = financials.FinalAmount;
        row.LineItemsJson = JsonSerializer.Serialize(financials.Items, ReserveInvoiceFinancialRules.JsonOptions);
        row.FinancialsConfirmedAt = DateTime.UtcNow;
        row.FinancialsConfirmedByUserId = actor.UserId;
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(ReserveInvoiceStatus.Success, new BaseResultDto<object>(true, View(row)));
    }

    public async Task<ReserveInvoiceResult> DeleteAsync(string kind, long reserveId, ReserveInvoiceActor actor, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        await _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{reserveId}", cancellationToken: cancellationToken);
        var access = await ReserveInvoiceAccess.CheckAsync(_context, kind, reserveId, actor.UserId, actor.IsAdmin, cancellationToken);
        if (!access.Exists) return new(ReserveInvoiceStatus.Missing);
        if (!access.CanEdit) return new(ReserveInvoiceStatus.Forbidden);
        await _context.ReserveInvoices.Where(i => i.Kind == kind && i.ReserveId == reserveId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(ReserveInvoiceStatus.Success, new BaseResultDto(true, Resource.Notification.Success));
    }

    private static object View(ReserveInvoice row) => new
    {
        row.Id, row.FileName, row.ContentType, row.CreatedAt, Size = row.Content.Length, ContentSha256 = ReserveInvoiceFileRules.ContentSha256(row.Content),
        Currency = "IRT", AmountsCurrency = "IRT", row.InvoiceCurrency, row.Subtotal, row.TaxAmount, row.TaxPercent,
        row.DiscountAmount, row.FinalAmount,
        Items = string.IsNullOrWhiteSpace(row.LineItemsJson) ? new List<ReserveInvoiceLine>()
            : JsonSerializer.Deserialize<List<ReserveInvoiceLine>>(row.LineItemsJson, ReserveInvoiceFinancialRules.JsonOptions),
        row.FinancialsConfirmedAt, row.FinancialsConfirmedByUserId
    };
}
