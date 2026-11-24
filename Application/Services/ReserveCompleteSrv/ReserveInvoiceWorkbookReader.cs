using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Application.Services.ReserveCompleteSrv
{
    public sealed record ReserveInvoiceWorkbookText(string Text, IReadOnlyList<string> Warnings);

    /// <summary>Reads saved XLSX cell values only. No formula engine, macro runner or external resource resolver is used.</summary>
    public static class ReserveInvoiceWorkbookReader
    {
        public static ReserveInvoiceWorkbookText Read(byte[] bytes)
        {
            try
            {
                if (bytes == null || bytes.Length == 0 || bytes.Length > 8 * 1024 * 1024)
                    throw Error("INVOICE_FILE_SIZE_INVALID", "فایل فاکتور باید حداکثر ۸ مگابایت باشد.");
                using var source = new MemoryStream(bytes, false);
                using (var zip = new ZipArchive(source, ZipArchiveMode.Read, true))
                {
                    if (zip.Entries.Count > 1000 || zip.Entries.Sum(e => e.Length) > 32L * 1024 * 1024)
                        throw Error("INVOICE_WORKBOOK_TOO_LARGE", "حجم بازشدهٔ فایل اکسل بیش از حد مجاز است.");
                    if (zip.Entries.Any(e => e.FullName.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)
                        || e.FullName.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase)
                        || e.FullName.StartsWith("xl/embeddings/", StringComparison.OrdinalIgnoreCase)))
                        throw Error("INVOICE_WORKBOOK_ACTIVE_CONTENT", "فایل فاکتور نباید ماکرو، پیوند خارجی یا فایل اجرایی جاسازی‌شده داشته باشد.");
                }
                source.Position = 0;
                using var workbook = SpreadsheetDocument.Open(source, false, new OpenSettings { AutoSave = false });
                var part = workbook.WorkbookPart;
                if (part?.Workbook == null) throw new InvalidDataException();
                var strings = part.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>().Select(x => x.InnerText).ToArray()
                    ?? Array.Empty<string>();
                var text = new StringBuilder();
                var warnings = new List<string>();
                var sheets = part.Workbook.Sheets?.Elements<Sheet>().ToArray() ?? Array.Empty<Sheet>();
                if (sheets.Length > 10) throw Error("INVOICE_WORKBOOK_TOO_LARGE", "حداکثر ۱۰ برگهٔ اکسل مجاز است.");
                var cellCount = 0;
                var valueCount = 0;
                foreach (var sheet in sheets)
                {
                    text.Append("Sheet: ").AppendLine(sheet.Name?.Value);
                    if (sheet.Id == null || part.GetPartById(sheet.Id.Value) is not WorksheetPart worksheet) continue;
                    foreach (var row in worksheet.Worksheet.Descendants<Row>())
                    {
                        var values = new List<string>();
                        foreach (var cell in row.Elements<Cell>())
                        {
                            if (++cellCount > 10000) throw Error("INVOICE_WORKBOOK_TOO_LARGE", "حداکثر ۱۰ هزار سلول فاکتور مجاز است.");
                            if (cell.CellFormula != null && !warnings.Contains("SPREADSHEET_CACHED_FORMULAS"))
                                warnings.Add("SPREADSHEET_CACHED_FORMULAS");
                            var value = cell.DataType?.Value == CellValues.InlineString ? cell.InlineString?.InnerText : cell.CellValue?.Text;
                            if (cell.DataType?.Value == CellValues.SharedString && int.TryParse(value, out var index))
                                value = index >= 0 && index < strings.Length ? strings[index] : null;
                            if (string.IsNullOrWhiteSpace(value)) continue;
                            valueCount++;
                            if (value.Length > 2000) throw Error("INVOICE_WORKBOOK_TOO_LARGE", "متن سلول اکسل بیش از حد مجاز است.");
                            values.Add((cell.CellReference?.Value ?? "?") + ":" + value.Replace('\r', ' ').Replace('\n', ' '));
                        }
                        if (values.Count > 0) text.AppendLine(string.Join(" | ", values));
                        if (text.Length > 100000) throw Error("INVOICE_WORKBOOK_TOO_LARGE", "متن فاکتور اکسل بیش از حد مجاز است.");
                    }
                }
                if (valueCount == 0) throw Error("INVOICE_WORKBOOK_EMPTY", "فایل اکسل دادهٔ خواندنی ندارد.");
                return new ReserveInvoiceWorkbookText(text.ToString(), warnings);
            }
            catch (InvoiceDataException) { throw; }
            catch (Exception ex) when (ex is InvalidDataException || ex is OpenXmlPackageException || ex is System.Xml.XmlException
                || ex is FormatException || ex is ArgumentException)
            { throw Error("INVOICE_WORKBOOK_INVALID", "فایل فاکتور باید یک فایل XLSX معتبر باشد."); }
        }

        private static InvoiceDataException Error(string code, string message) => new(code, message);
    }
}
