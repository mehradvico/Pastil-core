using Application.Common.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Application.Services.ReserveCompleteSrv
{
    public sealed record ReserveInvoiceLineSuggestion(decimal? DisplayAmount, string AmountSource, string MatchSource,
        decimal? CatalogUnitPrice, IReadOnlyList<ReserveInvoiceCatalogItem> Candidates);

    public static class ReserveInvoicePackageMatcher
    {
        private sealed record NameKey(string Compact, HashSet<string> Words);
        private sealed record Candidate(ReserveInvoiceCatalogItem Package, double Score, bool Covered);
        private static readonly Regex LabMarker = new(@"\(\s*پ\s*\)", RegexOptions.CultureInvariant);

        private static NameKey Key(string text)
        {
            var name = SearchNormalizeHelper.Normalize(LabMarker.Replace(text ?? "", " "));
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w != "و" && w != "آزمایش" && w != "ازمایش" && w != "کلی" && w != "خدمات").ToHashSet();
            return new NameKey(name.Replace(" ", ""), words);
        }

        private static Candidate Compare(NameKey row, NameKey name, string service, ReserveInvoiceCatalogItem package)
        {
            if (row.Compact.Length > 0 && row.Compact == name.Compact) return new(package, 1, true);
            if (name.Compact.Length > 0 && service.Length > 0 &&
                (row.Compact == service + name.Compact || row.Compact == name.Compact + service)) return new(package, 1, true);
            if (row.Words.Count == 0 || name.Words.Count == 0) return new(package, 0, false);
            var shared = row.Words.Count(name.Words.Contains);
            if (shared == row.Words.Count && shared == name.Words.Count) return new(package, 0.96, true);
            // Extra qualifiers on the package (size, formulation, etc.) require explicit review.
            var covered = shared >= 2 && shared == name.Words.Count;
            var score = 2.0 * shared / (row.Words.Count + name.Words.Count);
            return new(package, score, covered);
        }

        public static void AttachSuggestions(ReserveInvoiceFinancials invoice, IReadOnlyList<ReserveInvoiceCatalogItem> catalog)
        {
            var names = catalog.Select(p => (Package: p, Name: Key(p.Name), Service: Key(p.Service).Compact)).ToArray();
            var namesById = names.ToDictionary(c => c.Package.Id, c => c.Name.Compact);
            foreach (var row in invoice.Items)
            {
                var name = Key(row.Name);
                var modelId = row.MatchedPackageId;
                namesById.TryGetValue(modelId.GetValueOrDefault(), out var modelName);
                var ranked = names.Select(n => Compare(name, n.Name, n.Service, n.Package))
                    .Where(c => c.Score >= 0.5 || namesById[c.Package.Id] == modelName)
                    .OrderByDescending(c => c.Score)
                    .ThenByDescending(c => row.UnitPrice.HasValue && c.Package.CatalogUnitPrice == row.UnitPrice)
                    .ThenByDescending(c => c.Package.Id == modelId).ThenBy(c => c.Package.Id)
                    .Take(3).ToList();
                var best = ranked.FirstOrDefault();
                var nextScore = ranked.Count > 1 ? ranked[1].Score : 0;
                if (nextScore == 1) ranked.RemoveAll(c => c.Score < 1);
                // A unique literal name wins. For approximate names allow a margin for competing variants.
                ReserveInvoiceCatalogItem match = null;
                var source = ranked.Count > 0 ? "review" : "none";
                if (best != null && best.Covered &&
                    (best.Score == 1 ? nextScore < 1 : best.Score >= 0.8 && best.Score - nextScore >= 0.1))
                {
                    match = best.Package;
                    source = best.Score == 1 ? "exact" : "similar";
                }
                else if (ranked.Count == 1 && best.Package.Id == modelId && name.Compact.Length > 0 &&
                    !string.IsNullOrEmpty(modelName) && (best.Score == 0 || best.Covered))
                {
                    // Preserve an unopposed model alias (e.g. English on the invoice and Persian in the catalog).
                    match = best.Package;
                    source = "model";
                }
                row.MatchedPackageId = match?.Id;
                var (amount, amountSource) = DisplayAmount(row, match);
                row.Suggestion = new(amount, amountSource, source, match?.CatalogUnitPrice, ranked.Select(c => c.Package).ToArray());
            }
        }

        private static (decimal?, string) DisplayAmount(ReserveInvoiceLine row, ReserveInvoiceCatalogItem match)
        {
            if (row.TotalAmount.HasValue) return (row.TotalAmount, "totalAmount");
            if (row.NetAmount.HasValue) return (row.NetAmount, "netAmount");
            if (row.UnitPrice.HasValue) return (row.UnitPrice, "unitPrice");
            if (match?.CatalogUnitPrice != null) return (match.CatalogUnitPrice, "catalogUnitPrice");
            return (null, null);
        }
    }
}
