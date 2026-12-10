using Microsoft.Extensions.Caching.Memory;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Services.ProductSrvs.ProductSrv
{
    public enum ProductRelationKind { Similar, BoughtTogether }

    public sealed class ProductRelationIdCache(IMemoryCache cache)
    {
        private readonly record struct Key(ProductRelationKind Kind, long ProductId, int Take);
        private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
        private readonly ConcurrentDictionary<Key, Lazy<Task<IReadOnlyList<long>>>> _pending = new();

        public bool TryGet(ProductRelationKind kind, long productId, int take, out IReadOnlyList<long> ids) =>
            cache.TryGetValue(new Key(kind, productId, take), out ids);

        public Task<IReadOnlyList<long>> GetOrCreateAsync(ProductRelationKind kind, long productId, int take,
            Func<Task<List<long>>> rank)
        {
            var key = new Key(kind, productId, take);
            if (cache.TryGetValue(key, out IReadOnlyList<long> ids))
                return Task.FromResult(ids);

            return _pending.GetOrAdd(key, k => new Lazy<Task<IReadOnlyList<long>>>(() => PopulateAsync(k, rank))).Value;
        }

        private async Task<IReadOnlyList<long>> PopulateAsync(Key key, Func<Task<List<long>>> rank)
        {
            try
            {
                if (cache.TryGetValue(key, out IReadOnlyList<long> ids)) return ids;
                ids = Array.AsReadOnly((await rank()).ToArray());
                cache.Set(key, ids, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = Lifetime,
                    Size = 1,
                    Priority = CacheItemPriority.Low
                });
                return ids;
            }
            finally
            {
                _pending.TryRemove(key, out _);
            }
        }
    }
}
