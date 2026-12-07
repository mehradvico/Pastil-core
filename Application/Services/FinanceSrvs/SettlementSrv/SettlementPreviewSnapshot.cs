using Entities.Entities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Application.Services.FinanceSrvs.SettlementSrv
{
    public sealed record SettlementPreviewItem(string Type, string Id, double ProviderShare, double SiteShare,
        double DeliveryPrice = 0, SettlementKindEnum Activity = default);

    /// <summary>
    /// Fingerprint of the exact payable items and their stored shares. The preview and the
    /// transactional settlement selection use this same format; a total alone misses substitutions.
    /// </summary>
    public static class SettlementPreviewSnapshot
    {
        internal static (double Credit, double Debt, double Net) GetBalance(IEnumerable<SettlementPreviewItem> items)
        {
            double credit = 0, debt = 0;
            foreach (var item in InSnapshotOrder(items))
            {
                credit += Math.Max(item.ProviderShare, 0);
                debt += Math.Max(-item.ProviderShare, 0);
            }
            return (credit, debt, credit - debt);
        }

        private static IOrderedEnumerable<SettlementPreviewItem> InSnapshotOrder(IEnumerable<SettlementPreviewItem> items) =>
            items.OrderBy(i => i.Type, StringComparer.Ordinal).ThenBy(i => i.Id, StringComparer.Ordinal).ThenBy(i => i.Activity);

        public static string Create(long providerId, SettlementKindEnum kind, IEnumerable<SettlementPreviewItem> items)
        {
            var rows = InSnapshotOrder(items)
                .Select(i => new
                {
                    Type = kind == SettlementKindEnum.ProviderNet ? $"{(int)i.Activity}:{i.Type}" : i.Type,
                    i.Id,
                    ProviderShare = Amount(i.ProviderShare),
                    SiteShare = Amount(i.SiteShare),
                    DeliveryPrice = Amount(i.DeliveryPrice),
                }).ToList();
            var payload = JsonSerializer.Serialize(new { ProviderId = providerId, Kind = (int)kind, Items = rows });
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        }

        private static string Amount(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new InvalidOperationException("سهم ثبت‌شده معتبر نیست؛ پیش از تسویه ریز حساب بررسی شود.");
            return value == 0 ? "0" : value.ToString("R", CultureInfo.InvariantCulture);
        }

    }
}
