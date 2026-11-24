using System;
using System.IO;
using System.Security.Cryptography;

namespace Application.Services.ReserveCompleteSrv
{
    public static class ReserveInvoiceFileRules
    {
        public const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        public static string ContentSha256(byte[] content) => Convert.ToHexString(SHA256.HashData(content));

        public static string Detect(byte[] bytes, string fileName) => Detect(bytes, fileName, out _);

        public static string Detect(byte[] bytes, string fileName, out ReserveInvoiceWorkbookText workbook)
        {
            workbook = null;
            if (bytes == null || bytes.Length == 0 || bytes.Length > 8 * 1024 * 1024)
                throw new InvoiceDataException("INVOICE_FILE_SIZE_INVALID", "فایل فاکتور باید حداکثر ۸ مگابایت باشد.");
            if (bytes.Length >= 3 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff) return "image/jpeg";
            if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4e && bytes[3] == 0x47
                && bytes[4] == 0x0d && bytes[5] == 0x0a && bytes[6] == 0x1a && bytes[7] == 0x0a) return "image/png";
            if (bytes.Length >= 12 && bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F'
                && bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' && bytes[11] == 'P') return "image/webp";
            if (string.Equals(Path.GetExtension(fileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                workbook = ReserveInvoiceWorkbookReader.Read(bytes);
                return XlsxType;
            }
            throw new InvoiceDataException("INVOICE_FILE_TYPE_INVALID", "فرمت فاکتور باید JPG، PNG، WebP یا XLSX باشد.");
        }
    }
}
