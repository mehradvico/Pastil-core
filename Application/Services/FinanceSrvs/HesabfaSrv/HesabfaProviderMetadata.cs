using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    public sealed class HesabfaSettlementAccount
    {
        public string CardNumber { get; set; }
        public string Iban { get; set; }
        public string BankName { get; set; }
        public string Holder { get; set; }
    }

    public static class HesabfaProviderMetadata
    {
        public const string Start = "— مشخصات ارائه‌دهنده پاستیل —";
        public const string End = "— پایان مشخصات پاستیل —";

        public static string Card(string value)
        {
            var digits = Regex.Replace(HesabfaProviderProfileRules.Digits(value), @"[\s\-]", "");
            if (digits.Length != 16 || digits.Any(c => c < '0' || c > '9') || digits.Distinct().Count() < 2) return "";
            var sum = digits.Select((c, i) => { var n = (c - '0') * (i % 2 == 0 ? 2 : 1); return n > 9 ? n - 9 : n; }).Sum();
            return sum % 10 == 0 ? digits : "";
        }

        public static string Iban(string value)
        {
            var normalized = Regex.Replace(HesabfaProviderProfileRules.Digits(value).ToUpperInvariant(), @"[\s\-]", "");
            if (!normalized.StartsWith("IR", StringComparison.Ordinal)) normalized = "IR" + normalized;
            if (!Regex.IsMatch(normalized, @"^IR[0-9]{24}$")) return "";
            return BigInteger.Parse(normalized.Substring(4) + "1827" + normalized.Substring(2, 2)) % 97 == 1 ? normalized : "";
        }

        public static string Block(IEnumerable<string> businessNames, IEnumerable<HesabfaSettlementAccount> accounts)
        {
            var lines = new List<string>();
            var names = businessNames.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (names.Count > 0) lines.Add("فروشگاه‌ها و مراکز: " + string.Join(" | ", names));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var account in accounts)
            {
                var card = Card(account.CardNumber); var iban = Iban(account.Iban);
                if (card.Length == 0 && iban.Length == 0 || !seen.Add(card + "|" + iban)) continue;
                var fields = new[] { string.IsNullOrWhiteSpace(account.BankName) ? null : "بانک: " + account.BankName.Trim(),
                    string.IsNullOrWhiteSpace(account.Holder) ? null : "صاحب حساب: " + account.Holder.Trim(),
                    card.Length == 0 ? null : "کارت: " + card, iban.Length == 0 ? null : "شبا: " + iban };
                lines.Add("تسویه تأییدشده — " + string.Join(" | ", fields.Where(x => x != null)));
            }
            return lines.Count == 0 ? "" : Start + "\n" + string.Join("\n", lines) + "\n" + End;
        }

        public static string Merge(string original, string block)
        {
            if (string.IsNullOrWhiteSpace(block)) return original ?? "";
            original ??= "";
            var start = original.IndexOf(Start, StringComparison.Ordinal);
            var end = original.IndexOf(End, StringComparison.Ordinal);
            if (start < 0 && end < 0) return original.Length == 0 ? block : original + "\n\n" + block;
            if (start < 0 || end < start || original.IndexOf(Start, start + Start.Length, StringComparison.Ordinal) >= 0
                || original.IndexOf(End, end + End.Length, StringComparison.Ordinal) >= 0)
                throw new HesabfaException("بخش مشخصات پاستیل در یادداشت شخص نیاز به بررسی دارد.");
            return original.Substring(0, start) + block + original.Substring(end + End.Length);
        }
    }
}
