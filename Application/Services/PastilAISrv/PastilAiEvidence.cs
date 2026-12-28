using Application.Services.ProductSrvs.ProductSrv;
using Application.Common.Helpers;
using Microsoft.Extensions.Caching.Memory;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.PastilAISrv;

internal static class PastilAiEvidence
{
    private static readonly string[] TrustedSites = { "vet.cornell.edu", "wsava.org", "aaha.org", "fda.gov", "merckvetmanual.com" };

    // General pet questions use only topics from this list. Never forward chat, pet records or address data.
    private static readonly (string Topic, string[] Words)[] Topics =
    {
        ("food allergy veterinary evaluation", new[] { "حساسیت", "آلرژی", "الرژی" }),
        ("kidney disease nutrition veterinary care", new[] { "کلیه", "کلیوی", "رنال" }),
        ("urinary tract health", new[] { "ادرار", "مثانه" }),
        ("diabetes nutrition", new[] { "دیابت" }),
        ("vomiting diarrhea when to see a vet", new[] { "استفراغ", "اسهال", "بالا میاره" }),
        ("loss of appetite", new[] { "اشتها", "غذا نمیخور", "غذا نمی خور" }),
        ("food recalls", new[] { "فراخوان محصول", "فراخوان غذا", "ریکال" }),
        ("weight management nutrition", new[] { "چاقی", "اضافه وزن", "کاهش وزن" }),
        ("feeding nutrition life stage complete balanced food", new[] { "غذا", "تغذیه", "رژیم", "خوراک", "کنسرو", "پوچ" }),
        ("veterinary supplements safety", new[] { "مکمل", "ویتامین" }),
        ("vaccination guidelines", new[] { "واکسن", "واکسیناسیون" }),
        ("dental home care", new[] { "دندان", "مسواک" }),
        ("skin itching", new[] { "خارش", "ریزش مو" }),
        ("behavior positive reinforcement", new[] { "گاز میگیره", "گاز می گیره", "اضطراب", "پارس می", "رفتار" })
    };

    public static async Task<string> FindAsync(IHttpClientFactory factory, IMemoryCache cache, string question, PetSpecies species,
        LifeStage stage, CancellationToken cancellationToken)
    {
        if (factory == null) return null;
        var text = ProductRelationEngine.Normalize(question);
        var topics = Topics.Where(t => t.Words.Any(text.Contains)).Select(t => t.Topic).Take(2).ToArray();
        if (topics.Length == 0) return null;
        var key = Environment.GetEnvironmentVariable("PASTIL_AI_SERPER_API_KEY")?.Trim();
        var useSearch = !string.IsNullOrEmpty(key);
        if (!useSearch && !topics.Any(t => t.Contains("nutrition"))) return null;
        var subject = species switch
        {
            PetSpecies.Cat => stage == LifeStage.Junior ? "kitten" : "cat",
            PetSpecies.Dog => stage == LifeStage.Junior ? "puppy" : "dog",
            PetSpecies.Bird => "pet bird",
            PetSpecies.Small when text.Contains("خرگوش") => "rabbit",
            _ => "pet veterinary"
        };
        var query = $"{subject} {string.Join(" ", topics)} ({string.Join(" OR ", TrustedSites.Select(s => "site:" + s))})";
        var cacheKey = $"pastil-ai:reference:{useSearch}:{query}";
        if (cache != null && cache.TryGetValue(cacheKey, out string cached))
            return string.IsNullOrEmpty(cached) ? null : cached;
        string evidence = null;
        try
        {
            using var client = factory.CreateClient("PastilAiEvidence");
            evidence = useSearch
                ? await SearchAsync(client, query, key, cancellationToken)
                : await ReadFeedingGuideAsync(client, species, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
        catch (HttpRequestException) { }
        catch (JsonException) { }
        catch (FormatException) { }

        cache?.Set(cacheKey, evidence ?? string.Empty, new MemoryCacheEntryOptions
        {
            Size = 1,
            AbsoluteExpirationRelativeToNow = evidence == null ? TimeSpan.FromMinutes(5) : TimeSpan.FromHours(1)
        });
        return evidence;
    }

    private static async Task<string> ReadFeedingGuideAsync(HttpClient client, PetSpecies species, CancellationToken cancellationToken)
    {
        // Only fetch a fixed public guide. A result URL, catalog URL or link sent in chat is never fetched.
        var source = species switch
        {
            PetSpecies.Cat => "https://www.vet.cornell.edu/departments-centers-and-institutes/cornell-feline-health-center/health-information/health-topics/feeding-your-cat",
            PetSpecies.Dog => "https://www.vet.cornell.edu/departments-centers-and-institutes/riney-canine-health-center/canine-health-information/re-evaluating-your-dog-s-diet",
            PetSpecies.None => "https://www.fda.gov/animal-veterinary/animal-health-literacy/complete-and-balanced-pet-food",
            _ => null
        };
        if (source == null) return null;
        using var response = await client.GetAsync(source, cancellationToken);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType != "text/html") return null;
        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        var paragraphs = PlainTextContent.Normalize(html).Split('\n', StringSplitOptions.TrimEntries)
            .Where(line => line.Length is > 40 and < 1100 &&
                (line.Contains("life stage", StringComparison.OrdinalIgnoreCase) ||
                 line.Contains("complete and balanced", StringComparison.OrdinalIgnoreCase) ||
                 line.Contains("nutritional adequacy", StringComparison.OrdinalIgnoreCase)))
            .Take(2).ToList();
        if (paragraphs.Count == 0) return null;
        return "راهنمای عمومی تغذیه از صفحهٔ مرجع، بدون تأیید محصول خاص:\n" + JsonSerializer.Serialize(new { source, paragraphs });
    }

    internal static async Task<JsonDocument> SearchPublicTermsAsync(HttpClient client, string query, string key, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://google.serper.dev/search");
        request.Headers.Add("X-API-KEY", key);
        request.Content = new StringContent(JsonSerializer.Serialize(new { q = query, num = 6 }), Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private static async Task<string> SearchAsync(HttpClient client, string query, string key, CancellationToken cancellationToken)
    {
        using var json = await SearchPublicTermsAsync(client, query, key, cancellationToken);
        if (json == null || json.RootElement.ValueKind != JsonValueKind.Object ||
            !json.RootElement.TryGetProperty("organic", out var results) || results.ValueKind != JsonValueKind.Array) return null;

        var evidence = new List<string>();
        foreach (var result in results.EnumerateArray())
        {
            if (result.ValueKind != JsonValueKind.Object ||
                !result.TryGetProperty("link", out var link) || link.ValueKind != JsonValueKind.String ||
                !Uri.TryCreate(link.GetString(), UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                !string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort ||
                !TrustedSites.Any(site => uri.Host == site || uri.Host.EndsWith("." + site, StringComparison.Ordinal)) ||
                !result.TryGetProperty("snippet", out var snippet) || snippet.ValueKind != JsonValueKind.String)
                continue;
            var excerpt = snippet.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(excerpt)) continue;
            evidence.Add(JsonSerializer.Serialize(new { source = uri.AbsoluteUri, excerpt = excerpt[..Math.Min(450, excerpt.Length)] }));
            if (evidence.Count == 3) break;
        }
        return evidence.Count == 0 ? null : "گزیده‌های جست‌وجوی گوگل برای راهنمایی عمومی، بدون تأیید محصول خاص:\n" + string.Join("\n", evidence);
    }
}
