using System.Net;
using System.Text.RegularExpressions;

namespace Application.Common.Helpers
{
    internal static class PlainTextContent
    {
        public static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            var decoded = WebUtility.HtmlDecode(value);
            decoded = Regex.Replace(decoded, @"<(script|style)\b[^>]*>[\s\S]*?</\1>", " ", RegexOptions.IgnoreCase);
            decoded = Regex.Replace(decoded, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
            decoded = Regex.Replace(decoded, @"</(p|div|li|h[1-6])>", "\n", RegexOptions.IgnoreCase);
            decoded = Regex.Replace(decoded, @"<[^>]+>", " ");
            decoded = Regex.Replace(decoded, @"[^\S\r\n]+", " ");
            decoded = Regex.Replace(decoded, @" *(\r?\n) *", "$1");
            return Regex.Replace(decoded, @"(\r?\n){3,}", "\n\n").Trim();
        }
    }
}
