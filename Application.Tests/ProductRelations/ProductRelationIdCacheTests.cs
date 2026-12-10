using Application.Services.ProductSrvs.ProductSrv;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace Application.Tests.ProductRelations;

public class ProductRelationIdCacheTests
{
    [Fact]
    public async Task Concurrent_misses_share_a_ranking_and_later_hits_keep_its_order()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions { SizeLimit = 10 });
        var cache = new ProductRelationIdCache(memory);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ranked = new List<long> { 7, 2 };
        int calls = 0;
        async Task<List<long>> Rank()
        {
            Interlocked.Increment(ref calls);
            await release.Task;
            return ranked;
        }

        var first = cache.GetOrCreateAsync(ProductRelationKind.Similar, 1, 12, Rank);
        var second = cache.GetOrCreateAsync(ProductRelationKind.Similar, 1, 12, Rank);
        release.SetResult(true);
        await Task.WhenAll(first, second);
        ranked.Clear();
        Assert.True(cache.TryGet(ProductRelationKind.Similar, 1, 12, out var stored));
        Assert.Equal(new long[] { 7, 2 }, stored);
        var hit = await cache.GetOrCreateAsync(ProductRelationKind.Similar, 1, 12, Rank);
        Assert.Equal(1, calls);
        Assert.Equal(new long[] { 7, 2 }, hit);
    }

    [Fact]
    public async Task Kind_source_and_take_are_independent_and_empty_results_are_reused()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions { SizeLimit = 10 });
        var cache = new ProductRelationIdCache(memory);
        int calls = 0;
        Task<List<long>> Rank()
        {
            calls++;
            return Task.FromResult(new List<long>());
        }
        await cache.GetOrCreateAsync(ProductRelationKind.Similar, 1, 8, Rank);
        await cache.GetOrCreateAsync(ProductRelationKind.Similar, 1, 8, Rank);
        await cache.GetOrCreateAsync(ProductRelationKind.BoughtTogether, 1, 8, Rank);
        await cache.GetOrCreateAsync(ProductRelationKind.Similar, 2, 8, Rank);
        await cache.GetOrCreateAsync(ProductRelationKind.Similar, 1, 12, Rank);
        Assert.Equal(4, calls);
    }

    [Fact]
    public async Task Failed_ranking_is_retried()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions { SizeLimit = 10 });
        var cache = new ProductRelationIdCache(memory);
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetOrCreateAsync(ProductRelationKind.BoughtTogether, 1, 8,
            () => Task.FromException<List<long>>(new InvalidOperationException())));
        var ids = await cache.GetOrCreateAsync(ProductRelationKind.BoughtTogether, 1, 8, () => Task.FromResult(new List<long> { 2 }));
        Assert.Equal(new long[] { 2 }, ids);
    }
}
