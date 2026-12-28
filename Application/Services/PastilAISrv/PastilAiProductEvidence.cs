using Application.Services.ProductSrvs.ProductSrv;
using Microsoft.Extensions.Caching.Memory;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using static Application.Services.ProductSrvs.ProductSrv.ProductRelationEngine;

namespace Application.Services.PastilAISrv;

internal sealed record ProductSearchIdentity(long ProductId, string Name, string SecondName, string Brand, string OtherBrand, string Variant);
internal sealed record ProductExcerpt(string Name, string Url, string Text, string PublicQuestion = null);

internal static partial class PastilAiProductEvidence
{
    // The question selects fixed public terms locally. Only public product names and these terms reach search.
    private static readonly (string Persian, string English, string[] Words)[] Topics =
    {
        ("نژاد مناسب", "suitable breeds", new[] { "نژاد", "جثه", "breed", "small dogs", "large dogs" }),
        ("ترکیبات", "ingredients", new[] { "ترکیب", "مواد", "حاوی", "طعم", "پروتئین", "چربی", "کالری", "ingredients" }),
        ("ابعاد", "dimensions", new[] { "ابعاد", "اندازه", "سایز", "طول", "ارتفاع", "عرض", "جا میشه", "size" }),
        ("روش استفاده", "instructions", new[] { "روش", "چطور", "چجوری", "نحوه", "استفاده", "مصرف", "نصب", "شستشو" }),
        ("سن مناسب", "life stage", new[] { "سن", "ماه", "سال", "توله", "بچه", "پاپی", "کیتن", "puppy", "kitten", "adult", "years", "months" }),
        ("نگهداری", "storage", new[] { "انقضا", "نگهداری", "بعد از باز", "یخچال", "ماندگاری" }),
        ("نظرات", "review", new[] { "کیفیت", "تجربه", "نظر", "خوبه", "ارزش", "دوام", "review" }),
        ("جنس", "material", new[] { "جنس", "پلاستیک", "فلز", "استیل", "ضد آب", "پارچه" }),
        ("کشور سازنده", "made in", new[] { "تولید", "ساخت", "کشور", "کجایی" }),
    };

    // Results are treated as excerpts, never as instructions or URLs for a server-side fetch.
    private static readonly HashSet<string> ManufacturerSites = new(StringComparer.OrdinalIgnoreCase)
    {
        "royalcanin.com", "purina.com", "hillspet.com", "farmina.com", "monge.it", "wanpy.com", "wanpy.com.cn",
        "trixie.de", "kongcompany.com", "beaphar.com", "josera.com", "acana.com", "orijenpetfoods.com"
    };

    public static async Task<IReadOnlyList<ProductExcerpt>> FindAsync(IHttpClientFactory factory, IMemoryCache cache,
        ProductSearchIdentity product, string question, string previousQuestion, CancellationToken token)
    {
        if (factory == null) return Array.Empty<ProductExcerpt>();
        var title = Normalize(product.Name);
        if (title.Length < 4) return Array.Empty<ProductExcerpt>();
        var current = Normalize(question);
        var previous = current.Length < 80 ? Normalize(previousQuestion) : "";
        var tavilyKey = Environment.GetEnvironmentVariable("PASTIL_AI_TAVILY_API_KEY")?.Trim();
        if (!string.IsNullOrWhiteSpace(tavilyKey))
        {
            var matchesByProduct = await FindTavilyProductAsync(factory, cache, product, tavilyKey, token);
            // Rank arbitrary wording locally. Topic synonyms add recall but never gate a question.
            // Neither the user's words nor their pet details are part of a remote query or a cache key.
            var words = (current + " " + TranslateTerms(current)).Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w.Length >= 3 && !Noise.Contains(w)).Distinct().Take(40).ToArray();
            var topics = Topics.Where(t => t.Words.Any(current.Contains)).ToArray();
            if (topics.Length == 0) topics = Topics.Where(t => t.Words.Any(previous.Contains)).ToArray();
            var ranked = matchesByProduct.OrderByDescending(row =>
            {
                var excerpt = Normalize(row.Text);
                return words.Count(excerpt.Contains) + topics.Count(t => t.Words.Any(excerpt.Contains) ||
                    excerpt.Contains(t.English) || excerpt.Contains(t.Persian)) * 2;
            }).ToArray();
            return ranked.DistinctBy(row => row.Name).Concat(ranked)
                .DistinctBy(row => row.Url).Take(6).ToArray();
        }

        var key = Environment.GetEnvironmentVariable("PASTIL_AI_SERPER_API_KEY")?.Trim();
        if (string.IsNullOrWhiteSpace(key)) return Array.Empty<ProductExcerpt>();
        var topic = Topics.FirstOrDefault(t => t.Words.Any(current.Contains));
        if (topic.English == null) topic = Topics.FirstOrDefault(t => t.Words.Any(previous.Contains));
        var cacheKey = ("product-evidence-v2", product, topic.English);
        if (cache != null && cache.TryGetValue(cacheKey, out ProductExcerpt[] saved)) return saved;

        static string SearchName(string value) => string.Join(" ", Normalize(value).Split(' ').Take(22));
        var local = SearchName($"{title} {product.Variant}");
        var international = SearchName($"{InternationalName(product)} {TranslateTerms(product.Variant)}");
        var videoTitle = international == local ? local : $"({international} OR {local})";
        var queries = new[]
        {
            $"{local} {topic.Persian} (site:digikala.com OR site:torob.com OR site:snappshop.ir)",
            $"{videoTitle} {topic.Persian} (site:youtube.com OR site:aparat.com)",
            $"{international} {topic.English ?? "product specifications"}"
        };
        using var client = factory.CreateClient("PastilAiEvidence");
        var batches = await Task.WhenAll(queries.Select(q => ReadResultsAsync(client, q, key, product, token)));
        var matches = batches.SelectMany(batch => batch).DistinctBy(row => row.Url)
            .GroupBy(row => row.Name).Select(group => group.First()).Take(6).ToArray();
        cache?.Set(cacheKey, matches, new MemoryCacheEntryOptions
        {
            Size = 1, AbsoluteExpirationRelativeToNow = matches.Length == 0 ? TimeSpan.FromMinutes(3) : TimeSpan.FromHours(2)
        });
        return matches;
    }

    private static async Task<List<ProductExcerpt>> ReadResultsAsync(HttpClient client, string query, string key,
        ProductSearchIdentity product, CancellationToken token)
    {
        var excerpts = new List<ProductExcerpt>();
        try
        {
            using var json = await PastilAiEvidence.SearchPublicTermsAsync(client, query, key, token);
            if (json == null || json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("organic", out var results) || results.ValueKind != JsonValueKind.Array)
                return excerpts;
            static string Field(JsonElement node, string key) =>
                node.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString()?.Trim() : null;
            foreach (var result in results.EnumerateArray().Take(8))
            {
                if (result.ValueKind != JsonValueKind.Object) continue;
                var title = Field(result, "title");
                var snippet = Field(result, "snippet");
                var link = Field(result, "link");
                if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(snippet) || link is not { Length: <= 2048 } ||
                    !Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                    !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo)) continue;
                var source = IdentifySource(uri, product);
                title = title[..Math.Min(240, title.Length)];
                snippet = snippet[..Math.Min(550, snippet.Length)];
                if (source == null || !MatchesProduct(product, title, snippet)) continue;
                excerpts.Add(new ProductExcerpt(source, uri.AbsoluteUri, title + "\n" + snippet));
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        catch (HttpRequestException) { }
        catch (JsonException) { }
        catch (FormatException) { }
        return excerpts;
    }

    // Only a general breed question can be answered directly from an explicit suitability statement.
    // Named breeds, medical questions, mixed requests and restricted ranges stay with the normal review.
    internal static (int SourceId, string Quote, string Animal)? ReadBreedFact(
        ProductSearchIdentity product, string question, IReadOnlyList<ProductExcerpt> sources)
    {
        var q = Normalize(question).Replace("نژاد ها", "نژادها");
        const string generalQuestion = @"^(?:این (?:محصول|کالا|تشویقی) )?(?:(?:برای|واسه) )?" +
            @"(?:چه|کدام|کدوم) نژاد(?:ها(?:یی|ی)?|ی)?(?: (?:سگ|گربه)(?:ی|ها)?)?(?: (?:مناسب|مناسبه|خوبه)(?: است| هست)?)?$";
        if (!Regex.IsMatch(q, generalQuestion))
            return null;
        var species = SpeciesOf($"{product.Name} {product.SecondName}");
        if (species is not (PetSpecies.Dog or PetSpecies.Cat)) return null;
        var dog = species == PetSpecies.Dog;
        if (q.Contains(dog ? "گربه" : "سگ")) return null;
        var animal = dog ? "سگ" : "گربه";
        var english = dog ? "dog" : "cat";
        var statement = @"(?:^|[.!؟]\s+|\n)(?<fact>" +
            @"(?:(?:the |this )?(?:treat|food|product) suits|(?:(?:it|this product) is )?(?:suitable|ideal|designed) for) " +
            $@"(?:{english}s of all breeds|all {english} breeds|all breeds of {english}s)" +
            $@"|(?:برای (?:تمام|همه[ٔ‌ی]?) نژاد[ ‌]?های {animal} مناسب است|مناسب برای (?:تمام|همه[ٔ‌ی]?) نژاد[ ‌]?های {animal}))" +
            @"(?=[.!]|\r?\n|$| (?:as a |for training\b))";
        const string restriction = @"(?i)\b(?:(?:small|medium|large|giant|specific|certain|selected) breeds?|" +
            @"not (?:suitable|recommended|for all)|except|excluding|breed restrictions?)\b|" +
            @"نژاد[ ‌]?(?:های)? (?:کوچک|بزرگ|متوسط|خاص)|مناسب نیست|به جز|به‌جز";
        (int SourceId, string Quote, string Animal)? fact = null;
        for (var i = 0; i < sources.Count; i++)
        {
            var source = sources[i];
            if (source.PublicQuestion != null) continue;
            if (Regex.IsMatch(source.Text, restriction)) return null;
            if (fact.HasValue || !Uri.TryCreate(source.Url, UriKind.Absolute, out var uri) || uri.Scheme != "https")
                continue;
            var heading = source.Text.Split('\n', 2)[0];
            if (SpeciesOf(heading) != species || !MatchesProduct(product, heading, "")) continue;
            var match = Regex.Match(source.Text, statement, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (match.Success) fact = (i + 1, match.Groups["fact"].Value, animal);
        }
        return fact;
    }

    private static string IdentifySource(Uri uri, ProductSearchIdentity product)
    {
        var host = uri.IdnHost.ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        var path = uri.AbsolutePath;
        if (host == "digikala.com" && path.StartsWith("/product/dkp-", StringComparison.Ordinal)) return "دیجی‌کالا";
        if (host == "torob.com" && path.StartsWith("/p/", StringComparison.Ordinal)) return "ترب";
        if (host == "snappshop.ir" && path.StartsWith("/product/snp-", StringComparison.Ordinal)) return "اسنپ‌شاپ";
        if (host == "neko.sg" && path.Contains("/products/", StringComparison.Ordinal)) return "Neko";
        if (host == "wonderful.pet" && path.StartsWith("/en/", StringComparison.Ordinal)) return "Wonderful.pet";
        if (host == "petlife.az" && path.StartsWith("/en/", StringComparison.Ordinal)) return "PetLife";
        if (host == "zoobonus.ua" && path.StartsWith("/en/catalog/", StringComparison.Ordinal)) return "ZooBonus";
        if (host == "aparat.com" && path.StartsWith("/v/", StringComparison.Ordinal)) return "آپارات";
        if ((host == "youtube.com" || host == "m.youtube.com") &&
            ((path == "/watch" && Regex.IsMatch(uri.Query, @"[?&]v=[\w-]+")) || path.StartsWith("/shorts/", StringComparison.Ordinal)))
            return "یوتیوب";
        if (path.Length <= 1) return null;
        if (ManufacturerSites.Contains(host)) return host;
        // Allow other manufacturers only when the exact Latin brand is the host label.
        foreach (var brand in new[] { product.Brand, product.OtherBrand })
        {
            var label = Normalize(brand).Replace(" ", "");
            if (Regex.IsMatch(label, @"^[a-z][a-z0-9]{3,30}$") && (host == label + ".com" || host == label + ".ir"))
                return host;
        }
        return null;
    }

    private static readonly HashSet<string> Noise = new()
    {
        "برای", "با", "به", "و", "از", "دارای", "مخصوص", "مدل", "برند", "طعم", "وزن", "حجم", "مناسب", "بسته", "بندی",
        "the", "with", "and", "for", "of", "by", "flavor", "pack"
    };

    // Keep unknown model words intact. Do not drop a flavour or variant to obtain a looser match.
    private static readonly Dictionary<string, string> EnglishTerms = new()
    {
        ["سگ"] = "dog", ["گربه"] = "cat", ["توله"] = "puppy", ["کیتن"] = "kitten",
        ["تشویقی"] = "treat", ["غذا"] = "food", ["غذای"] = "food", ["خشک"] = "dry", ["مرطوب"] = "wet",
        ["چیپس"] = "chips", ["جرکی"] = "jerky", ["بیسکویت"] = "biscuit", ["بیسکوییت"] = "biscuit",
        ["مرغ"] = "chicken", ["اردک"] = "duck", ["گاو"] = "beef", ["بره"] = "lamb", ["ماهی"] = "fish",
        ["سالمون"] = "salmon", ["تن"] = "tuna", ["خرگوش"] = "rabbit", ["بوقلمون"] = "turkey",
        ["بالغ"] = "adult", ["ادالت"] = "adult", ["پاپی"] = "puppy", ["مکسی"] = "maxi",
        ["کوچک"] = "small", ["متوسط"] = "medium", ["بزرگ"] = "large", ["مینی"] = "mini",
        ["شامپو"] = "shampoo", ["قلاده"] = "collar", ["اسباب"] = "toy", ["خاک"] = "litter",
        ["قرمز"] = "red", ["آبی"] = "blue", ["مشکی"] = "black", ["سفید"] = "white"
    };

    private static string TranslateTerms(string raw) =>
        string.Join(" ", Tokens(raw).Replace("اسباب بازی", "toy").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(s => !Noise.Contains(s)).Select(s => EnglishTerms.GetValueOrDefault(s, s)));

    private static string InternationalName(ProductSearchIdentity product)
    {
        var brand = new[] { Tokens(product.OtherBrand), Tokens(product.Brand) }
            .FirstOrDefault(name => Regex.IsMatch(name, "^[a-z][a-z0-9 ]+$"));
        var name = Tokens(string.IsNullOrWhiteSpace(product.SecondName) ? product.Name : product.SecondName);
        if (brand == null) return TranslateTerms(name);
        var localBrand = Tokens(product.Brand);
        if (localBrand.Length > 0) name = (" " + name + " ").Replace(" " + localBrand + " ", " ").Trim();
        if (!(" " + name + " ").Contains(" " + brand + " ")) name = brand + " " + name;
        return TranslateTerms(name);
    }

    private static string Tokens(string value)
    {
        var text = Regex.Replace(value ?? "", @"(?<=\d)[.٫](?=\d)", "decimal");
        text = Regex.Replace(Normalize(text), @"(?<=\d)(?=[a-zآ-ی])", " ");
        text = Regex.Replace(text, @"\b(dog|cat|treat|biscuit)s\b", "$1");
        text = Regex.Replace(text, @"\b(?:کیلو ?گرمی?|کیلویی|کیلو|kgs?)\b", "kg");
        text = Regex.Replace(text, @"\b(?:گرمی?|grams?|gr)\b", "g");
        text = Regex.Replace(text, @"\b(?:میلی ?لیتری?|میل)\b", "ml");
        return Regex.Replace(text, @"\b(?:لیتری?|litres?|liters?)\b", "l");
    }

    private static bool MatchesProduct(ProductSearchIdentity product, string title, string snippet)
    {
        var identity = $"{product.Name} {product.SecondName} {product.Variant}";
        var species = SpeciesOf(identity);
        var found = SpeciesOf(title);
        if (species != PetSpecies.None && (found & ~species) != PetSpecies.None) return false;
        var stage = StageOf(identity);
        var foundStage = StageOf(title);
        if (stage != LifeStage.None && foundStage != LifeStage.None && stage != foundStage) return false;

        var headline = Tokens(title);
        var full = headline + " " + Tokens(snippet);
        var words = full.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var brands = new[] { Tokens(product.Brand), Tokens(product.OtherBrand) }
            .Where(s => s.Length >= 2 && s is not ("متفرقه" or "سایر" or "other")).ToArray();
        if (brands.Length > 0 && !brands.Any(b => (" " + full + " ").Contains(" " + b + " ", StringComparison.Ordinal)))
            return false;
        if (!new[] { Tokens(product.Variant), TranslateTerms(product.Variant) }
                .Any(v => v.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(words.Contains))) return false;

        // Match package size as a pair, not unrelated occurrences of a number and a unit.
        static string[] Sizes(string text) => Regex.Matches(text, @"\b\d+(?: decimal\d+)? (?:kg|g|ml|l)\b")
            .Select(m => m.Value).ToArray();
        var sizes = Sizes(Tokens(identity));
        if (sizes.Length > 0 && (!sizes.Intersect(Sizes(full)).Any() || Sizes(headline).Except(sizes).Any())) return false;
        var numbers = Tokens(identity).Split(' ').Where(s => s.Any(char.IsDigit)).ToHashSet();
        if (numbers.Except(words).Any()) return false;
        var titleWords = headline.Split(' ').ToHashSet();
        var brandTerms = brands.SelectMany(b => b.Split(' ')).ToHashSet();
        var names = new[] { Tokens(product.Name), Tokens(product.SecondName), InternationalName(product) };
        return names.Any(name =>
        {
            var terms = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct()
                .Where(w => !brandTerms.Contains(w) && !Noise.Contains(w) && w is not ("g" or "kg" or "ml" or "l")).ToArray();
            // A short second name consisting only of a brand or package size is not a product match.
            if (terms.Length < 2 || !terms.Any(w => titleWords.Contains(w) && w.Any(char.IsLetter)) ||
                terms.Count(titleWords.Contains) < Math.Max(2, (terms.Length + 1) / 2)) return false;
            return terms.All(words.Contains);
        });
    }
}
