using Microsoft.Extensions.Caching.Memory;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using static Application.Services.ProductSrvs.ProductSrv.ProductRelationEngine;

namespace Application.Services.PastilAISrv;

internal static partial class PastilAiProductEvidence
{
    private static readonly string[] ProductDomains =
        { "digikala.com", "torob.com", "snappshop.ir", "aparat.com", "youtube.com" };

    // Bound the number of locks independently of catalog size. Concurrent questions share each completed lookup.
    private static readonly SemaphoreSlim[] ProductSearchLocks =
        Enumerable.Range(0, 128).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    private static async Task<ProductExcerpt[]> FindTavilyProductAsync(IHttpClientFactory factory, IMemoryCache cache,
        ProductSearchIdentity product, string key, CancellationToken token)
    {
        var local = Normalize($"{product.Name} {product.Variant}");
        var international = InternationalQuery(product);
        using var client = factory.CreateClient("PastilAiEvidence");
        client.Timeout = TimeSpan.FromSeconds(6);
        var results = await Task.WhenAll(
            CachedSearchAsync(client, cache, product, key, local, true, token),
            CachedSearchAsync(client, cache, product, key, international, false, token));
        return results.SelectMany(rows => rows).DistinctBy(row => row.Url).ToArray();
    }

    private static string InternationalQuery(ProductSearchIdentity product)
    {
        var name = InternationalName(product);
        // Persian names often put the category before the flavour. Preserve the terms used for validation.
        if (string.IsNullOrWhiteSpace(product.SecondName))
        {
            name = Regex.Replace(name, @"\btreat (dog|cat) (chips|biscuit|jerky) (chicken|duck|beef|lamb|fish|salmon|turkey|rabbit)\b",
                "$3 $2 $1 treats");
        }
        var terms = $"{name} {TranslateTerms(product.Variant)}".Trim();
        terms = Regex.Replace(terms, @"(\d+) decimal(\d+)", "$1.$2");
        return Regex.Replace(terms, @"(\d) (kg|g|ml|l)\b", "$1$2");
    }

    private static async Task<ProductExcerpt[]> CachedSearchAsync(HttpClient client, IMemoryCache cache,
        ProductSearchIdentity product, string key, string query, bool local, CancellationToken token)
    {
        // No user identifiers, prompt, price or AI answers are part of the shared cache.
        if (string.IsNullOrWhiteSpace(query)) return Array.Empty<ProductExcerpt>();
        var cacheKey = ("tavily-product-v1", product, local);
        if (cache != null && cache.TryGetValue(cacheKey, out ProductExcerpt[] hit)) return hit;

        var index = (int)((ulong)product.ProductId % (ulong)(ProductSearchLocks.Length / 2)) * 2 + (local ? 0 : 1);
        var gate = ProductSearchLocks[index];
        await gate.WaitAsync(token);
        try
        {
            if (cache != null && cache.TryGetValue(cacheKey, out ProductExcerpt[] filled)) return filled;
            var results = await SearchTavilyAsync(client, product, key, query, local, token);
            // Cache an outage only briefly, and never evict a valid result from the other search.
            var ttl = results == null ? TimeSpan.FromMinutes(1)
                : results.Length == 0 ? TimeSpan.FromHours(2) : TimeSpan.FromDays(7);
            results ??= Array.Empty<ProductExcerpt>();
            cache?.Set(cacheKey, results, new MemoryCacheEntryOptions
            {
                Size = Math.Max(1, results.Length * 2), AbsoluteExpirationRelativeToNow = ttl
            });
            return results;
        }
        finally { gate.Release(); }
    }

    private static async Task<ProductExcerpt[]> SearchTavilyAsync(HttpClient client, ProductSearchIdentity product,
        string key, string query, bool local, CancellationToken token)
    {
        var payload = new Dictionary<string, object>
        {
            ["query"] = query[..Math.Min(query.Length, 280)],
            ["search_depth"] = "basic", ["max_results"] = 14,
            ["include_answer"] = false, ["include_raw_content"] = false
        };
        if (local) payload["include_domains"] = ProductDomains;
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.tavily.com/search");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        try
        {
            using var response = await client.SendAsync(request, token);
            if (!response.IsSuccessStatusCode) return null;
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("results", out var items) || items.ValueKind != JsonValueKind.Array)
                return null;
            var matches = new List<ProductExcerpt>();
            static string Field(JsonElement item, string name) =>
                item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString()?.Trim() : null;
            foreach (var item in items.EnumerateArray().Take(14))
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var url = Field(item, "url");
                var title = Field(item, "title");
                var content = Field(item, "content");
                if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(content) ||
                    url is not { Length: <= 2048 } || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                    uri.Scheme != "https" || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo)) continue;
                var source = IdentifySource(uri, product);
                if (source == null || matches.Any(row => row.Url == uri.AbsoluteUri)) continue;
                title = title[..Math.Min(title.Length, 240)];
                content = content[..Math.Min(content.Length, 2400)];
                // The tail can contain a different flavour or size from a suggested product.
                var related = Regex.Match(content,
                    @"(?im)^\s*#{0,5}\s*(?:related products|you may also like|محصولات مرتبط|کالاهای مشابه)\s*$");
                if (related.Success) content = content[..related.Index].TrimEnd();
                if (!MatchesProduct(product, title, content)) continue;
                matches.Add(new ProductExcerpt(source, uri.AbsoluteUri, title + "\n" + content));
            }
            return matches.OrderByDescending(row => MatchesProduct(product, row.Text.Split('\n')[0], ""))
                .Take(8).ToArray();
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
        catch (HttpRequestException) { return null; }
        catch (JsonException) { return null; }
    }
}
