using Application.Common.Helpers;
using ClosedXML.Excel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace Application.Services.Accounting.UserSrv
{
    internal static class UserMobileExcel
    {
        private static readonly Regex Separators = new(@"[\s\p{Cf}()-]");
        private static readonly Regex ArabicDigits = new("[٠-٩]");
        private static readonly Regex IranianMobile = new(@"\A(?:\+98|0098|98|0)?(9[0-9]{9})\z");

        public static byte[] Create(IEnumerable<string> mobiles, CancellationToken cancellationToken)
        {
            var recipients = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var mobile in mobiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var digits = ArabicDigits.Replace(mobile.ToEnglishDigits(),
                    digit => ((char)('0' + digit.Value[0] - '٠')).ToString());
                var match = IranianMobile.Match(Separators.Replace(digits, string.Empty));
                if (match.Success)
                    recipients.Add("0" + match.Groups[1].Value);
            }

            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Recipients");
            var column = worksheet.Column(1);
            column.Width = 18;
            column.Style.NumberFormat.Format = "@";

            var row = 1;
            foreach (var mobile in recipients)
                worksheet.Cell(row++, 1).Value = mobile;

            cancellationToken.ThrowIfCancellationRequested();
            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }
    }
}
