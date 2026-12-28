using Application.Common.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.ProductSrvs.ProductSrv
{
    // Only searchable text is cached. Visibility, seller, price and inventory are read at query time.
    public sealed class ProductSearchCatalog
    {
        internal sealed record Row(long Id, string Name, string SecondName, string Label, long? BrandId,
            string Brand, string BrandAlias, string Category, string Parent);

        private readonly List<ProductSearchDocument> _documents = new();
        private readonly Dictionary<string, List<ProductSearchDocument>> _byWord = new();
        private readonly Dictionary<long, List<ProductSearchDocument>> _byBrand = new();
        private readonly string[] _sortedWords = [];
        private readonly Dictionary<string, HashSet<long>> _brands = new();
        private readonly HashSet<string> _nameWords = new();
        private readonly Dictionary<string, List<Breed>> _breeds = new();
        private sealed record Breed(string Name, PetSpecies Species);
        public SearchVocabulary Vocabulary { get; }
        internal static readonly ProductSearchCatalog Empty = new();

        private ProductSearchCatalog() => Vocabulary = SearchVocabulary.Empty;

        internal ProductSearchCatalog(List<Row> products, ILookup<long, string> features,
            IEnumerable<(string Name, string Label, string Pet)> breeds)
        {
            var brands = products.Where(p => p.BrandId.HasValue).DistinctBy(p => p.BrandId).ToList();
            foreach (var brand in brands)
            {
                AddBrand(brand.BrandId.Value, brand.Brand);
                AddBrand(brand.BrandId.Value, brand.BrandAlias);
            }
            Vocabulary = SearchVocabulary.Build(products.SelectMany(p => new[] { p.Name, p.SecondName })
                .Concat(brands.SelectMany(p => new[] { p.Brand, p.BrandAlias })));
            foreach (var breed in breeds)
            {
                var species = ProductRelationEngine.SpeciesOf(breed.Pet);
                if (species == PetSpecies.None) continue;
                AddBreed(breed.Name, species);
                AddBreed(breed.Label, species);
            }
            // Common short forms where the registry carries the full breed or a specific variety.
            foreach (var word in new[] { "ژرمن", "جرمن", "شپرد", "german", "shepherd", "هاسکی", "husky", "شیتزو", "پامرانین",
                         "پودل", "poodle", "بولداگ", "bulldog", "لابرادور", "labrador", "تریر", "اسپیتز", "رتریور", "روتوایلر" })
                AddBreed(word, PetSpecies.Dog);

            var categoryKinds = products.Select(p => p.Category ?? "").Distinct()
                .ToDictionary(category => category, ProductRelationEngine.KindOfText);
            foreach (var row in products)
            {
                var name = SearchNormalizeHelper.Normalize($"{row.Name} {row.SecondName}").Trim();
                var tokens = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                _nameWords.UnionWith(tokens);
                var fields = SearchNormalizeHelper.Normalize(
                    $"{row.Brand} {row.BrandAlias} {row.Category} {row.Parent} {row.Label} {string.Join(" ", features[row.Id])}");
                var breedWords = FindBreedWords(tokens, out var breedSpecies);
                var species = SpeciesOf(name);
                if (species == PetSpecies.None) species = ProductRelationEngine.SpeciesOf(row.Category);
                if (species == PetSpecies.None) species = ProductRelationEngine.SpeciesOf(row.Parent);
                if (species == PetSpecies.None) species = breedSpecies;
                var size = tokens.Select(ProductSearchMatcher.SizeOf).FirstOrDefault(s => s != null);
                var kind = categoryKinds[row.Category ?? ""];
                if (kind == null && (tokens.Contains("غذا") || tokens.Contains("غذای")))
                    kind = ProductRelationEngine.KindOfText(name);
                var document = new ProductSearchDocument(row.Id, row.BrandId, $" {name} ", $" {fields} ", species,
                    breedWords.Count > 0, ProductRelationEngine.StageOf(name), kind, size);
                _documents.Add(document);
                if (row.BrandId is long brandId)
                {
                    if (!_byBrand.TryGetValue(brandId, out var branded)) _byBrand[brandId] = branded = new();
                    branded.Add(document);
                }
                foreach (var token in tokens.Union(fields.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
                {
                    if (!_byWord.TryGetValue(token, out var bucket)) _byWord[token] = bucket = new();
                    bucket.Add(document);
                }
            }
            _sortedWords = _byWord.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray();
        }

        internal IEnumerable<List<ProductSearchDocument>> Lookup(string alternative)
        {
            var key = alternative.Trim().Split(' ')[0];
            if (alternative.EndsWith(' '))
            {
                if (_byWord.TryGetValue(key, out var exact)) yield return exact;
                yield break;
            }

            // For an unfinished word, only visit the contiguous range of matching prefixes.
            var start = Array.BinarySearch(_sortedWords, key, StringComparer.Ordinal);
            if (start < 0) start = ~start;
            for (var i = start; i < _sortedWords.Length && _sortedWords[i].StartsWith(key, StringComparison.Ordinal); i++)
                yield return _byWord[_sortedWords[i]];
        }

        private void AddBrand(long id, string name)
        {
            var key = SearchNormalizeHelper.NormalizeNoSpace(name);
            if (key.Length < 2 || key.All(char.IsDigit) || ProductSearchMatcher.IsAlias(key)) return;
            if (!_brands.TryGetValue(key, out var ids)) _brands[key] = ids = new();
            ids.Add(id);
        }

        // Prefer a complete registered brand over a shorter overlapping name, with or without spaces.
        private (HashSet<long> Ids, HashSet<string> Words) FindBrand(string[] words)
        {
            for (var length = words.Length; length > 0; length--)
            {
                for (var start = 0; start + length <= words.Length; start++)
                {
                    var key = string.Join("", words, start, length).Replace(" ", "");
                    if (_brands.TryGetValue(key, out var ids))
                        return (ids, words.Skip(start).Take(length).ToHashSet());
                }
            }
            return ([], []);
        }

        private void AddBreed(string value, PetSpecies species)
        {
            var name = SearchNormalizeHelper.Normalize(value).Trim();
            if (name.Length < 3 || name is "سایر" or "other" or "mixed" or "اهلی") return;
            var first = name.Split(' ')[0];
            if (!_breeds.TryGetValue(first, out var list)) _breeds[first] = list = new();
            list.Add(new Breed(name, species));
        }

        private HashSet<string> FindBreedWords(string[] words, out PetSpecies species)
        {
            species = PetSpecies.None;
            var found = new HashSet<string>();
            var text = $" {string.Join(" ", words)} ";
            foreach (var word in words)
            {
                if (!_breeds.TryGetValue(word, out var candidates)) continue;
                // e.g. «Royal Gramma» is a fish, «Royal» alone is also part of a food brand.
                var match = candidates.Where(b => text.Contains($" {b.Name} ", StringComparison.Ordinal))
                    .MaxBy(b => b.Name.Length);
                if (match == null) continue;
                species |= match.Species;
                found.UnionWith(match.Name.Split(' '));
            }
            return found;
        }

        private static PetSpecies SpeciesOf(string text)
        {
            var species = ProductRelationEngine.SpeciesOf(text);
            foreach (var word in text.Split(' '))
                species |= word switch
                {
                    "هاپو" or "پاپی" or "سگها" or "canine" or "puppies" => PetSpecies.Dog,
                    "پیشی" or "گربهها" or "feline" or "kittens" => PetSpecies.Cat,
                    _ => PetSpecies.None
                };
            return species;
        }

        internal ProductSearchMatches Search(string query, bool exact = false)
        {
            var plan = exact ? SearchVocabulary.Empty.Plan(query) : Plan(query);
            var words = plan.Words.Select(w => w.Corrected ?? w.Word).ToArray();
            var brand = FindBrand(words);
            var description = words.Where(word => !brand.Words.Contains(word)).ToArray();
            var breedWords = FindBreedWords(description, out var breedSpecies);
            var species = SpeciesOf(string.Join(" ", description)) | breedSpecies;
            var matcher = new ProductSearchMatcher(plan, species, breedWords, _nameWords, exact, brand.Ids, brand.Words);
            var scores = new Dictionary<long, int>();
            var pool = brand.Ids.Count == 1 ? _byBrand[brand.Ids.First()] : _documents;
            foreach (var document in matcher.Candidates(this, pool))
            {
                var score = matcher.Score(document);
                if (score > 0) scores.Add(document.Id, score);
            }
            return new ProductSearchMatches(plan, scores);
        }

        internal SearchQueryPlan Plan(string query)
        {
            var plan = Vocabulary.Plan(query);
            var words = plan.Words.ToArray();
            var original = words.Select(w => w.Word).ToArray();
            var breeds = FindBreedWords(original, out _);
            var brand = FindBrand(original);
            // An unrecognized word can be a model, weight or variety. Never silently remove it.
            var changed = plan.IgnoredWords.Count > 0;
            for (var i = 0; i < words.Length; i++)
            {
                var word = words[i].Word;
                if (_nameWords.Contains(word)) continue;
                // A breed may be known to the registry before any product mentions it.
                if (brand.Words.Contains(word) || breeds.Contains(word) || SearchPhonetics.HasDigit(word) || ProductSearchMatcher.IsAlias(word))
                {
                    words[i] = new SearchWordPlan { Word = word, Strong = true };
                    changed = true;
                    continue;
                }
                if (words.Length < 2 || word.Length < 4) continue;
                var correction = ContextualCorrection(word, words);
                if (correction == null) continue;
                words[i] = new SearchWordPlan { Word = word, Corrected = correction, Strong = true, Tokens = [correction] };
                changed = true;
            }
            if (!changed) return plan;
            var effective = string.Join(" ", words.Select(w => w.Corrected ?? w.Word));
            return new SearchQueryPlan
            {
                Words = words,
                NormalizedQuery = plan.NormalizedQuery,
                CorrectedQuery = effective != plan.NormalizedQuery ? effective : null
            };
        }

        // A short typo is ambiguous on its own. Prefer the spelling actually used with the other words.
        private string ContextualCorrection(string word, SearchWordPlan[] words)
        {
            var anchors = words.Where(w => w.Word != word && !w.Unmatched && w.Word.Length >= 2)
                .Select(w => $" {w.Corrected ?? w.Word} ").ToArray();
            if (anchors.Length == 0) return null;
            var counts = new Dictionary<string, int>();
            var candidates = anchors.Select(anchor => anchor.Trim().Split(' ')[0])
                .Where(_byWord.ContainsKey).Select(key => _byWord[key]).MinBy(bucket => bucket.Count);
            if (candidates == null) return null;
            foreach (var doc in candidates)
            {
                if (!anchors.All(anchor => doc.Name.Contains(anchor, StringComparison.Ordinal))) continue;
                foreach (var token in doc.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct())
                {
                    if (token.Length < 4 || Math.Abs(token.Length - word.Length) > 1 || token == word
                        || (token[0] != word[0] && token[^1] != word[^1]) || SearchPhonetics.HasDigit(token)) continue;
                    if (SearchPhonetics.EditDistance(word, token, 1) == 1)
                        counts[token] = counts.GetValueOrDefault(token) + 1;
                }
            }
            var best = counts.OrderByDescending(c => c.Value).Take(2).ToArray();
            if (best.Length == 0 || (best.Length == 2 && best[0].Value == best[1].Value)) return null;
            return best[0].Key;
        }
    }

    internal sealed record ProductSearchDocument(long Id, long? BrandId, string Name, string Fields, PetSpecies Species,
        bool HasBreed, LifeStage Stage, string CategoryKind, string Size);

    internal sealed record ProductSearchMatches(SearchQueryPlan Plan, Dictionary<long, int> Scores);
}
