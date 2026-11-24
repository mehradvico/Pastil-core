using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Common.Helpers
{
    /// <summary>
    /// Pet sizes on profiles and venue packages. A null package restriction applies to every pet.
    /// </summary>
    public static class VenuePetSizes
    {
        public const string ExtraSmall = "XS";
        public const string Small = "S";
        public const string Medium = "M";
        public const string Large = "L";
        public const string ExtraLarge = "XL";
        public const string Giant = "G";
        public static readonly string[] All = { ExtraSmall, Small, Medium, Large, ExtraLarge, Giant };

        private static readonly Dictionary<string, string> Codes = new(StringComparer.OrdinalIgnoreCase)
        {
            [ExtraSmall] = ExtraSmall, [Small] = Small, [Medium] = Medium,
            [Large] = Large, [ExtraLarge] = ExtraLarge, [Giant] = Giant,
            ["Small"] = Small, ["Medium"] = Medium, ["Large"] = Large, ["Giant"] = Giant,
            ["کوچک"] = Small, ["متوسط"] = Medium, ["بزرگ"] = Large,
        };
        private static readonly HashSet<string> LegacyAll = new(StringComparer.OrdinalIgnoreCase) { "Small", "Medium", "Large" };

        public static string One(string value) =>
            value != null && Codes.TryGetValue(value.Trim(), out var code) ? code : null;

        /// <summary>
        /// A nonempty list takes precedence over CSV. Old clients selected all three English names for an unrestricted package.
        /// </summary>
        public static bool TryNormalizeSet(string csv, IEnumerable<string> list, out string normalized)
        {
            normalized = null;
            var tokens = list?.ToArray();
            if (tokens == null || tokens.Length == 0)
            {
                if (string.IsNullOrWhiteSpace(csv)) return true;
                tokens = csv.Split(',', '،');
            }
            var picked = new HashSet<string>();
            var legacyNamesOnly = true;
            foreach (var token in tokens)
            {
                var size = One(token);
                if (size == null)
                    return false;
                picked.Add(size);
                legacyNamesOnly &= LegacyAll.Contains(token.Trim());
            }
            if (picked.Count == All.Length || (legacyNamesOnly && picked.Count == LegacyAll.Count))
                return true;
            normalized = string.Join(",", All.Where(picked.Contains));
            return true;
        }

        /// <summary>Keep a malformed restriction visible so that a reader can distinguish it from an unrestricted package.</summary>
        public static string ForRead(string stored) =>
            TryNormalizeSet(stored, null, out var normalized) ? normalized : stored;

        public static List<string> Split(string stored)
        {
            if (!TryNormalizeSet(stored, null, out var normalized)) return new List<string> { stored };
            return normalized?.Split(',').ToList() ?? new List<string>();
        }

        public static bool Matches(string stored, string petSize)
        {
            if (!TryNormalizeSet(stored, null, out var normalized)) return false;
            return normalized == null || normalized.Split(',').Contains(One(petSize));
        }

        // Classify only distinct stored strings in the scoped query. Filtering package rows, counts and paging stay in SQL.
        // An ordinal column comparison also prevents the database's default collation folding corrupt text into a valid code.
        private const string SizeCollation = "Latin1_General_100_BIN2";

        private static IQueryable<string> StoredSets<T>(IQueryable<T> packages) where T : class =>
            packages.Select(p => EF.Functions.Collate(EF.Property<string>(p, "PetSize"), SizeCollation)).Distinct();

        public static IQueryable<T> WhereMatches<T>(IQueryable<T> packages, IEnumerable<string> petSizes) where T : class =>
            FilterSets(packages, StoredSets(packages).ToList(), petSizes);

        public static async Task<IQueryable<T>> WhereMatchesAsync<T>(IQueryable<T> packages, IEnumerable<string> petSizes,
            CancellationToken ct = default) where T : class =>
            FilterSets(packages, await StoredSets(packages).ToListAsync(ct), petSizes);

        private static IQueryable<T> FilterSets<T>(IQueryable<T> packages, IEnumerable<string> storedSets, IEnumerable<string> petSizes)
            where T : class
        {
            var sizes = (petSizes ?? Array.Empty<string>()).Select(One).Distinct().DefaultIfEmpty().ToArray();
            var accepted = storedSets.Where(stored => stored != null && sizes.All(size => Matches(stored, size))).ToArray();
            return packages.Where(p => EF.Property<string>(p, "PetSize") == null
                || accepted.Contains(EF.Functions.Collate(EF.Property<string>(p, "PetSize"), SizeCollation)));
        }
    }
}
