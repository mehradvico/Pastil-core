using Application.Common.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.ProductSrvs.ProductSrv
{
    internal sealed class ProductSearchMatcher
    {
        private readonly PetSpecies _species;
        private readonly string _phrase;
        private readonly Term[] _terms;
        private readonly string _foodSize;
        private readonly bool _metalPen;
        private readonly bool _breedFood;
        private readonly LifeStage _stage;
        private readonly HashSet<long> _brandIds;

        private sealed record Term(string Word, string[] Alternatives, string[] Split, bool Breed, bool Brand = false)
        {
            public string Literal { get; } = $" {Word} ";
            public bool ModelName { get; } = SizeOf(Word) != null && IsAlias(Word);

            public bool Matches(string text)
            {
                foreach (var term in Alternatives)
                    if (text.Contains(term, StringComparison.Ordinal)) return true;
                if (Split.Length == 0) return false;
                foreach (var part in Split)
                    if (!text.Contains(part, StringComparison.Ordinal)) return false;
                return true;
            }
        }

        internal ProductSearchMatcher(SearchQueryPlan plan, PetSpecies species, HashSet<string> breeds,
            HashSet<string> nameWords, bool exact, HashSet<long> brandIds, HashSet<string> brandWords)
        {
            _species = species;
            _brandIds = brandIds;
            _terms = plan.Words.Where(w => w.Word is not ("و" or "برای"))
                .Select(w => exact ? new Term(w.Word, [$" {w.Word} "], [], false)
                    : BuildTerm(w, nameWords, breeds, brandWords)).ToArray();
            var words = _terms.Select(t => t.Word).ToArray();
            _phrase = $" {string.Join(" ", words)} ";
            _stage = ProductRelationEngine.StageOf(_phrase);
            if (exact) return;
            _metalPen = words.Contains("پارک") && words.Contains("فلزی");
            _breedFood = breeds.Count > 0 && (_stage != LifeStage.None || words.Any(w => w is "غذا" or "غذای" or "خوراک" or "food"))
                && _terms.Any(t => !t.Breed && !t.Brand && t.Word is not ("سگ" or "گربه" or "dog" or "cat"
                    or "غذا" or "غذای" or "خوراک" or "food" or "خشک" or "مرطوب" or "نژاد")
                    && ProductRelationEngine.StageOf(t.Word) == LifeStage.None);
            if (_stage != LifeStage.None)
                _foodSize = words.Select(SizeOf).FirstOrDefault(size => size != null);
        }

        internal static string SizeOf(string word) => word switch
        {
            "ماکسی" or "مکسی" or "maxi" or "بزرگ" or "large" => "large",
            "مینی" or "mini" or "کوچک" or "small" => "small",
            "مدیوم" or "medium" or "متوسط" => "medium",
            _ => null
        };

        private static string[] Equivalents(string word) => word switch
        {
            "غذا" or "غذای" or "خوراک" or "food" => ["غذا", "غذای", "خوراک", "food"],
            "ادالت" or "ادلت" or "adult" or "بالغ" => ["ادالت", "ادلت", "adult", "بالغ"],
            "پاپی" or "puppy" or "توله" => ["پاپی", "puppy", "توله"],
            "کیتن" or "kitten" => ["کیتن", "kitten"],
            "سگ" or "هاپو" or "dog" or "dogs" => ["سگ", "سگان", "سگها", "dog", "dogs", "canine", "توله", "puppy"],
            "گربه" or "پیشی" or "cat" or "cats" => ["گربه", "گربهها", "cat", "cats", "feline", "کیتن", "kitten"],
            "مکسی" or "ماکسی" or "maxi" => ["مکسی", "ماکسی", "maxi"],
            "مینی" or "mini" => ["مینی", "mini"],
            "مدیوم" or "medium" => ["مدیوم", "medium"],
            "فلزی" => ["فلزی", "فلز", "استیل", "metal", "steel"],
            "ژرمن" or "جرمن" or "german" => ["ژرمن", "جرمن", "german"],
            "شپرد" or "shepherd" => ["شپرد", "shepherd"],
            _ => []
        };

        internal static bool IsAlias(string word) => Equivalents(word).Length > 0;

        private static Term BuildTerm(SearchWordPlan word, HashSet<string> nameWords, HashSet<string> breeds, HashSet<string> brandWords)
        {
            var key = word.Corrected ?? word.Word;
            var split = key.Contains(' ') ? key.Split(' ').Select(part => $" {part} ").ToArray() : [];
            var variants = word.Corrected != null || IsAlias(key) ? new[] { key } : word.Tokens.Append(key);
            // Only incomplete words may prefix-match. A whole word like «پارک» must not match «پارکدار».
            var partial = !nameWords.Contains(key) && word.Corrected == null && !SearchPhonetics.HasDigit(key) && !IsAlias(key);
            var alternatives = variants.Concat(Equivalents(key)).Distinct()
                .Select(value => partial && value == key ? $" {value}" : $" {value} ").ToArray();
            return new Term(key, alternatives, split, breeds.Contains(key), brandWords.Contains(key));
        }

        // Any valid match must contain every mandatory term. Start with the smallest union of synonyms.
        internal IEnumerable<ProductSearchDocument> Candidates(ProductSearchCatalog catalog, List<ProductSearchDocument> pool)
        {
            if (_terms.Length == 0) return [];
            var limit = pool.Count;
            List<ProductSearchDocument>[] smallest = null;
            foreach (var term in _terms)
            {
                if (term.Brand || (_breedFood && term.Breed) || (_metalPen && term.Word == "فلزی")) continue;
                var buckets = term.Alternatives.SelectMany(catalog.Lookup).Distinct().ToArray();
                if (buckets.Length == 0) return [];
                var count = buckets.Sum(bucket => bucket.Count);
                if (count >= limit) continue;
                smallest = buckets;
                limit = count;
            }
            if (smallest == null) return pool;
            return smallest.Length == 1 ? smallest[0] : smallest.SelectMany(bucket => bucket).DistinctBy(p => p.Id);
        }

        internal int Score(ProductSearchDocument product)
        {
            if (_brandIds.Count > 0 && (!product.BrandId.HasValue || !_brandIds.Contains(product.BrandId.Value))) return 0;
            if (_species != PetSpecies.None && product.Species != _species) return 0;
            if (_stage != LifeStage.None && product.Stage != LifeStage.None && product.Stage != _stage) return 0;
            if (_foodSize != null && product.Size != null && product.Size != _foodSize) return 0;
            if (_metalPen && !product.Name.Contains(" پارک ")) return 0;

            var score = 95;
            foreach (var term in _terms)
            {
                if (term.Brand || product.Name.Contains(term.Literal, StringComparison.Ordinal)) continue;
                if (term.Matches(product.Name))
                {
                    score = Math.Min(score, 85);
                    continue;
                }
                if (term.ModelName) return 0;
                if (term.Matches(product.Fields))
                {
                    score = Math.Min(score, 75);
                    continue;
                }
                if (_metalPen && term.Word == "فلزی" && IsEnclosure(product.Name))
                {
                    score = Math.Min(score, 70);
                    continue;
                }
                if (_breedFood && term.Breed && !product.HasBreed && IsFood(product))
                {
                    score = Math.Min(score, 65);
                    continue;
                }
                return 0;
            }
            return product.Name.Contains(_phrase, StringComparison.Ordinal) ? 110 : score;
        }

        private static bool IsFood(ProductSearchDocument product) =>
            product.CategoryKind is "food" or "wet_food" or "dry_food";

        private static bool IsEnclosure(string name) =>
            (name.Contains(" محدودکننده ") || name.Contains(" محدود کننده ") || name.Contains(" حصار ") || name.Contains(" فنس "))
            && !name.Contains(" پلاستیکی ") && !name.Contains(" پارچه ای ") && !name.Contains(" چوبی ");
    }
}
