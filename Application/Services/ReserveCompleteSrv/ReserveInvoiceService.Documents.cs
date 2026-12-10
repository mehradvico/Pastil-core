using Application.Common.Dto.Input;
using Application.Common.Dto.Result;
using Application.Services.ReserveCompleteSrv.Dto;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReserveCompleteSrv;

#nullable enable

public sealed partial class ReserveInvoiceService
{
    private const int MaxFileBytes = 8 * 1024 * 1024;
    private const int MaxReserveBytes = 64 * 1024 * 1024;
    private const int MaxFiles = 32;

    public async Task<ReserveInvoiceResult> DocumentsAsync(string kind, long reserveId, ReserveInvoiceActor actor, CancellationToken cancellationToken)
    {
        var access = await ReserveInvoiceAccess.CheckAsync(_context, kind, reserveId, actor.UserId, actor.IsAdmin, cancellationToken);
        if (!access.Exists) return new(ReserveInvoiceStatus.Missing);
        if (!access.CanRead) return new(ReserveInvoiceStatus.Forbidden);

        var rows = await _context.ReserveInvoices.AsNoTracking().Where(i => i.Kind == kind && i.ReserveId == reserveId)
            .OrderBy(i => i.Id).ToListAsync(cancellationToken);
        var documents = rows.Where(i => i.ParentInvoiceId == null).ToArray();
        var pages = rows.ToLookup(i => i.ParentInvoiceId);
        var total = documents.Where(i => i.FinancialsConfirmedAt.HasValue).Sum(i => i.FinalAmount ?? 0);
        return new(ReserveInvoiceStatus.Success, new BaseResultDto<object>(true, new
        {
            Currency = "IRT",
            ConfirmedTotal = total,
            AllConfirmed = documents.Length > 0 && documents.All(i => i.FinancialsConfirmedAt.HasValue && i.FinalAmount.HasValue),
            Documents = documents.Select(i => View(i, pages[i.Id].ToArray())).ToArray()
        }));
    }

    public async Task<ReserveInvoiceResult> AddDocumentFileAsync(string kind, long reserveId, ReserveInvoiceActor actor, UploadedFile? file,
        string? corners, long? parentInvoiceId, CancellationToken cancellationToken)
    {
        if (kind is not ("clinic" or "groomer")) return new(ReserveInvoiceStatus.Missing);
        var access = await ReserveInvoiceAccess.CheckAsync(_context, kind, reserveId, actor.UserId, actor.IsAdmin, cancellationToken);
        if (!access.Exists) return new(ReserveInvoiceStatus.Missing);
        if (!access.CanEdit) return new(ReserveInvoiceStatus.Forbidden);
        if (file == null || file.Length is <= 0 or > MaxFileBytes)
            return ReserveInvoiceResult.Invalid(new InvoiceDataException("INVOICE_FILE_SIZE_INVALID", "فایل فاکتور باید حداکثر ۸ مگابایت باشد."));

        byte[] content;
        string mime;
        var fileName = Path.GetFileName(file.FileName ?? "invoice");
        try
        {
            using var memory = new MemoryStream();
            await using (var input = file.OpenReadStream()) await input.CopyToAsync(memory, cancellationToken);
            content = memory.ToArray();
            mime = ReserveInvoiceFileRules.Detect(content, fileName);
            if (mime != ReserveInvoiceFileRules.XlsxType)
                (content, mime, fileName) = RectifyPhoto(content, mime, fileName, corners);
            else if (parentInvoiceId.HasValue)
                return ReserveInvoiceResult.Invalid(new InvoiceDataException("INVOICE_PAGE_MUST_BE_PHOTO", "صفحهٔ فاکتور باید عکس باشد."));
        }
        catch (InvoiceDataException e) { return ReserveInvoiceResult.Invalid(e); }

        await using var transaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        await _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{reserveId}", cancellationToken: cancellationToken);
        access = await ReserveInvoiceAccess.CheckAsync(_context, kind, reserveId, actor.UserId, actor.IsAdmin, cancellationToken);
        if (!access.Exists) return new(ReserveInvoiceStatus.Missing);
        if (!access.CanEdit) return new(ReserveInvoiceStatus.Forbidden);
        var rows = await _context.ReserveInvoices.AsNoTracking().Where(i => i.Kind == kind && i.ReserveId == reserveId)
            .OrderBy(i => i.Id).ToListAsync(cancellationToken);
        var parent = parentInvoiceId.HasValue ? rows.FirstOrDefault(i => i.Id == parentInvoiceId.Value && i.ParentInvoiceId == null) : null;
        if (parentInvoiceId.HasValue && parent == null) return new(ReserveInvoiceStatus.Missing);
        if (parent?.ContentType == ReserveInvoiceFileRules.XlsxType)
            return ReserveInvoiceResult.Invalid(new InvoiceDataException("INVOICE_WORKBOOK_HAS_NO_PAGES", "برای عکس، فاکتور جداگانه ثبت کنید."));

        var hash = ReserveInvoiceFileRules.ContentSha256(content);
        var duplicate = rows.FirstOrDefault(i => ReserveInvoiceFileRules.ContentSha256(i.Content) == hash);
        if (duplicate != null)
        {
            if (duplicate.ParentInvoiceId == parentInvoiceId)
            {
                var root = parent ?? duplicate;
                return new(ReserveInvoiceStatus.Success, new BaseResultDto<object>(true, View(root,
                    rows.Where(i => i.ParentInvoiceId == root.Id).ToArray())));
            }
            return new(ReserveInvoiceStatus.Changed, new { isSuccess = false, errorCode = "INVOICE_FILE_DUPLICATE",
                message = "این تصویر در فاکتور دیگری از همین رزرو ثبت شده است." });
        }
        if (rows.Count >= MaxFiles || rows.Sum(i => (long)i.Content.Length) + content.Length > MaxReserveBytes)
            return ReserveInvoiceResult.Invalid(new InvoiceDataException("INVOICE_RESERVE_LIMIT", "سقف تعداد یا حجم فایل‌های فاکتور این رزرو پر شده است."));

        if (parent != null)
        {
            _context.Entry(parent).State = EntityState.Unchanged;
            ResetFinancials(parent);
        }
        var row = new ReserveInvoice
        {
            Kind = kind, ReserveId = reserveId, IsAdditional = true, ParentInvoiceId = parentInvoiceId,
            Content = content, ContentType = mime, FileName = fileName[..Math.Min(fileName.Length, 255)],
            UploadedByUserId = actor.UserId, CreatedAt = DateTime.UtcNow
        };
        await _context.ReserveInvoices.AddAsync(row, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new(ReserveInvoiceStatus.Success, new BaseResultDto<object>(true, parent == null ? View(row)
            : View(parent, rows.Where(i => i.ParentInvoiceId == parent.Id).Append(row).ToArray())));
    }

    private Task<ReserveInvoice[]> InvoicePagesAsync(string kind, long reserveId, long rootId, CancellationToken cancellationToken) =>
        _context.ReserveInvoices.AsNoTracking().Where(i => i.Kind == kind && i.ReserveId == reserveId && i.ParentInvoiceId == rootId)
            .OrderBy(i => i.Id).ToArrayAsync(cancellationToken);

    private static (byte[] Content, string Mime, string Name) RectifyPhoto(byte[] content, string mime, string name, string? corners)
    {
        var photo = ReserveInvoicePhoto.Rectify(content, mime, corners ?? "");
        if (photo.Length > MaxFileBytes)
            throw new InvoiceDataException("INVOICE_FILE_SIZE_INVALID", "خروجی برش باید حداکثر ۸ مگابایت باشد. عکس را با اندازهٔ مناسب ارسال کنید.");
        return (photo, "image/png", Path.GetFileNameWithoutExtension(name) + ".png");
    }

    private static object FileView(ReserveInvoice row) => new
    {
        row.Id, row.FileName, row.ContentType, Size = row.Content.Length, ContentSha256 = ReserveInvoiceFileRules.ContentSha256(row.Content)
    };

    private static string DocumentHash(ReserveInvoice root, IReadOnlyList<ReserveInvoice> pages)
    {
        var primaryHash = ReserveInvoiceFileRules.ContentSha256(root.Content);
        if (pages.Count == 0) return primaryHash;
        var hashes = pages.OrderBy(i => i.Id).Select(i => ReserveInvoiceFileRules.ContentSha256(i.Content)).Prepend(primaryHash);
        return ReserveInvoiceFileRules.ContentSha256(Encoding.ASCII.GetBytes(string.Join("\n", hashes)));
    }

    private static string? NormalizeInvoiceNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return string.Concat(value.Trim().Normalize(NormalizationForm.FormKC).ToUpperInvariant().Select(ch =>
        {
            var digit = CharUnicodeInfo.GetDecimalDigitValue(ch);
            return digit < 0 ? ch : (char)('0' + digit);
        }));
    }
}
