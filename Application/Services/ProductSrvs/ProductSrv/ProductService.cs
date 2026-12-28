using AngleSharp.Dom;
using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Helpers;
using Application.Services.CategorySrv.Iface;
using Application.Services.CommonSrv.SearchSrv.Dto;
using Application.Services.CommonSrv.SearchSrv.Iface;
using Application.Services.Filing.PictureSrv.Dto;
using Application.Services.Order.ShippingSrv.Iface;
using Application.Services.ProductSrv.Dto;
using Application.Services.ProductSrvs.ProductCategorySrv.Iface;
using Application.Services.ProductSrvs.ProductItemSrv;
using Application.Services.ProductSrvs.ProductItemSrv.Dto;
using Application.Services.ProductSrvs.ProductPictureSrv.Iface;
using Application.Services.ProductSrvs.ProductSrv.Dto;
using Application.Services.ProductSrvs.ProductSrv.Iface;
using AutoMapper;
using Dapper;
using Entities.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using Application.Common.Interface;
using RestSharp;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using System.Threading;
namespace Application.Services.ProductSrvs.ProductSrv
{
    public class ProductService : IProductService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly ICategoryService _categoryService;
        private readonly IProductCategoryService _productCategoryService;
        private readonly IProductPictureService _productPictureService;
        private readonly IStoreWorkingHourService _workingHourService;
        private readonly ProductRelationIdCache _relationIds;
        private readonly ILogger<ProductService> _logger;
        private const int MaxBatchSearchTerms = 40;

        private readonly string connectionString;

        private readonly ISearchVocabularyService _searchVocabulary;

        public ProductService(IDataBaseContext _context, IConfiguration config, IMapper mapper, ICategoryService categoryService,
            IProductCategoryService productCategoryService, IProductPictureService productPictureService,
            ISearchVocabularyService searchVocabulary, IStoreWorkingHourService workingHourService, ProductRelationIdCache relationIds,
            ILogger<ProductService> logger)
        {
            this._searchVocabulary = searchVocabulary;
            this._context = _context;
            this.mapper = mapper;
            this._categoryService = categoryService;
            this._productCategoryService = productCategoryService;
            this._productPictureService = productPictureService;
            _workingHourService = workingHourService;
            _relationIds = relationIds;
            _logger = logger;
            this.connectionString = config.GetValue<string>(
            "connection");
        }

        private static readonly System.Linq.Expressions.Expression<Func<Product, string>> SearchableName =
            s => (s.Name + " " + (s.SecondName ?? "")).Replace("ي", "ی").Replace("ك", "ک");

        private sealed class SearchTermHolder(string value)
        {
            public string Value { get; } = value;
        }

        /// <summary>شرط «یکی از معادل‌های این کلمه در نام هست»: «یا» بین معادل‌ها و «و» بین اجزای هر معادل.</summary>
        public static System.Linq.Expressions.Expression<Func<Product, bool>> NameMatchesAny(IEnumerable<string[]> likeTerms)
        {
            var contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
            System.Linq.Expressions.Expression body = null;
            foreach (var alternative in likeTerms)
            {
                System.Linq.Expressions.Expression all = null;
                foreach (var part in alternative)
                {
                    var value = System.Linq.Expressions.Expression.Property(
                        System.Linq.Expressions.Expression.Constant(new SearchTermHolder(part)), nameof(SearchTermHolder.Value));
                    var call = System.Linq.Expressions.Expression.Call(SearchableName.Body, contains, value);
                    all = all == null ? call : System.Linq.Expressions.Expression.AndAlso(all, call);
                }
                if (all == null) continue;
                body = body == null ? all : System.Linq.Expressions.Expression.OrElse(body, all);
            }
            body ??= System.Linq.Expressions.Expression.Constant(true);
            return System.Linq.Expressions.Expression.Lambda<Func<Product, bool>>(body, SearchableName.Parameters[0]);
        }

        private static Expression<Func<Product, bool>> InStockForSearch(long? storeId) =>
            p => p.StatusId == (long)ProductStatusEnum.ProductStatus_Available && p.Price > 0 && p.PictureId.HasValue
                && p.ProductItems.Any(i => i.Active && i.SystemActive && !i.Deleted && i.Quantity > 0 && i.Price > 0
                    && i.Store.Active && !i.Store.Deleted && (!storeId.HasValue || i.StoreId == storeId));

        private IQueryable<Product> FilterProducts(ProductInputDto searchDto, out SearchQueryPlan searchPlan, bool applyStoreFilters = true,
            bool searchItemBarcodes = false, ProductSearchMatches matches = null)
        {
            searchPlan = matches?.Plan;
            var query = _context.Products.AsNoTracking().IgnoreAutoIncludes().Where(s => !s.Deleted);

            if (searchDto.Available == true)
            {
                query = query.Where(s => s.Active && s.StatusId != (long)ProductStatusEnum.ProductStatus_Draft);
            }
            else
            {
                if (searchDto.Active.HasValue)
                {
                    query = query.Where(s => s.Active == searchDto.Active.Value);
                }
            }


            if (matches != null)
            {
                var ids = matches.Scores.Keys.ToArray();
                query = query.Where(p => EF.Parameter(ids).Contains(p.Id));
                if (searchDto.InStock is bool inStock)
                {
                    var available = InStockForSearch(searchDto.StoreId);
                    query = query.Where(inStock ? available :
                        Expression.Lambda<Func<Product, bool>>(Expression.Not(available.Body), available.Parameters));
                }
            }
            else if (searchDto.InStock == true)
            {
                query = query.Where(s => s.Status.Label == ProductStatusEnum.ProductStatus_Available.ToString());
            }
            else if (searchDto.InStock == false)
            {
                query = query.Where(s => s.Status.Label != ProductStatusEnum.ProductStatus_Available.ToString());
            }

            if (searchDto.HasPicture is bool hasPicture &&
                (searchDto.IsAdmin ? !AdminStoreProductCatalog.Enabled(searchDto) : searchDto.Available == true))
            {
                query = query.Where(product => product.PictureId.HasValue == hasPicture);
                if (!searchDto.IsAdmin && searchDto.InStock == true && hasPicture)
                {
                    query = query.Where(product => product.ProductItems.Any(item =>
                        item.Active && item.SystemActive && !item.Deleted && item.Quantity > 0 && item.Price > 0 &&
                        item.Store.Active && !item.Store.Deleted &&
                        (!searchDto.StoreId.HasValue || item.StoreId == searchDto.StoreId.Value)));
                }
            }
            if (searchDto.CreateStoreId.HasValue)
            {
                query = query.Where(s => s.StoreId == searchDto.CreateStoreId);
            }
            if (searchDto.Status.HasValue)
            {
                query = query.Where(s => s.Status.Label == searchDto.Status.ToString());
            }
            if (searchDto.Type.HasValue)
            {
                query = query.Where(s => s.Type.Label == searchDto.Type.ToString());
            }
            if (searchDto.Distance != null && searchDto.Distance.DistanceMeter > 0)
            {
                var point = mapper.Map<Point>(searchDto.Distance);
                query = query.Where(s => s.Location != null && s.Location.Distance(point) < searchDto.Distance.DistanceMeter);
            }
            if (matches == null && !string.IsNullOrWhiteSpace(searchDto.Q))
            {
                searchPlan = (_searchVocabulary?.Products ?? SearchVocabulary.Empty).Plan(searchDto.Q);
                var names = searchItemBarcodes ? _context.Products.AsNoTracking() : query;
                bool hasNameTerms = false;
                foreach (var word in searchPlan.Words)
                {
                    if (searchDto.Available == true && searchPlan.IgnoredWords.Contains(word.Word)) continue;
                    names = names.Where(NameMatchesAny(word.LikeTerms));
                    hasNameTerms = true;
                }
                if (searchItemBarcodes)
                {
                    var nameIds = names.Select(p => p.Id);
                    var term = searchDto.Q.Trim();
                    var barcodeIds = ProductItemBarcode.Matching(_context.ProductItems, ProductItemBarcode.Normalize(term), searchDto.StoreId)
                        .Select(i => i.ProductId);
                    query = query.Where(p => (hasNameTerms && nameIds.Contains(p.Id)) || p.CodeValue == term || barcodeIds.Contains(p.Id));
                }
                else query = names;
            }

            if (searchDto.PriceFrom.HasValue)
            {
                query = query.Where(s => s.Price >= searchDto.PriceFrom);
            }
            if (searchDto.PriceTo.HasValue)
            {
                query = query.Where(s => s.Price <= searchDto.PriceTo);
            }
            if (searchDto.NotId.HasValue)
            {
                query = query.Where(s => s.Id != searchDto.NotId);
            }
            if (searchDto.BrandIds != null && searchDto.BrandIds.Any())
            {
                query = query.Where(s => s.BrandId.HasValue && searchDto.BrandIds.Contains(s.BrandId.Value));
            }
            if (searchDto.HasDiscount.HasValue)
            {
                query = query.Where(s => s.DiscountGroupId.HasValue == searchDto.HasDiscount.Value);
            }
            if (!string.IsNullOrEmpty(searchDto.DiscountGroupLabel))
            {
                query = query.Where(s => s.DiscountGroupId.HasValue && (s.DiscountGroup.Label == searchDto.DiscountGroupLabel));
            }
            if (searchDto.CategoryIds != null && searchDto.CategoryIds.Any())
            {
                if (searchDto.IsAndCategories)
                    foreach (var categoryId in searchDto.CategoryIds)
                    {
                        query = query.Where(s => s.Categories.Any(a => a.Id == categoryId));
                    }
                else
                    query = query.Where(s => s.Categories.Any(x => searchDto.CategoryIds.Contains(x.Id)));

            }
            else if (searchDto.CategoryLabels != null && searchDto.CategoryLabels.Any())
            {
                if (searchDto.IsAndCategories)
                    query = query.Where(s => searchDto.CategoryLabels.All(a => s.Categories.Select(c => c.Label).Contains(a)));
                else
                    query = query.Where(s => s.Categories.Any(x => searchDto.CategoryLabels.Contains(x.Label)));

            }
            if (searchDto.FeatureItemIds != null && searchDto.FeatureItemIds.Any())
            {
                query = query.Where(s => s.ProductFeatureValues.Any(x => x.FeatureItemId.HasValue && searchDto.FeatureItemIds.Any(a => a.Equals(x.FeatureItemId.Value))));

            }
            if (searchDto.StoreId.HasValue)
            {
                query = FilterByStore(query, searchDto);

                if (AdminStoreProductCatalog.Enabled(searchDto))
                {
                    query = query.Where(p => p.ProductItems.Any(i => i.StoreId == searchDto.StoreId.Value && !i.Deleted));
                    if (applyStoreFilters && (searchDto.HasPicture.HasValue || searchDto.StoreAvailable.HasValue ||
                        searchDto.StoreHasPrice.HasValue || searchDto.StoreHasStock.HasValue))
                    {
                        var storeFilterIds = AdminStoreProductCatalog.Filter(
                            AdminStoreProductCatalog.States(query, searchDto.StoreId.Value), searchDto).Select(s => s.Id);
                        query = query.Where(p => storeFilterIds.Contains(p.Id));
                    }
                }

            }
            return query;
        }

        private static IQueryable<Product> FilterByStore(IQueryable<Product> query, ProductInputDto input) =>
            input.ApplyStorePrice
                ? query.Where(p => p.ProductItems.Any(i => i.StoreId == input.StoreId && i.Active && !i.Deleted))
                : query.Where(p => p.ProductItems.Any(i => i.StoreId == input.StoreId));

        private static IQueryable<Product> OrderProducts(IQueryable<Product> query, ProductInputDto searchDto, ProductSearchMatches matches)
        {
            IOrderedQueryable<Product> ordered = null;
            var prioritizeInStockPictures = searchDto.Available == true && !searchDto.IsAdmin && searchDto.PrioritizeInStockPictures;
            if (searchDto.Available == true)
            {
                ordered = matches != null && !searchDto.InStock.HasValue
                    ? query.OrderByDescending(InStockForSearch(searchDto.StoreId))
                    : query.OrderByDescending(s => s.StatusId == (long)ProductStatusEnum.ProductStatus_Available && s.Price > 0);
                if (prioritizeInStockPictures)
                {
                    ordered = ordered.ThenByDescending(s => s.StatusId == (long)ProductStatusEnum.ProductStatus_Available && s.Price > 0 && s.PictureId.HasValue);
                }
                if (matches != null && searchDto.SortBy is SortEnum.Default or SortEnum.New)
                {
                    // Rank before paging. Explicit price, sales and popularity sorts keep their normal order.
                    var tiers = matches.Scores.GroupBy(pair => pair.Value).OrderByDescending(group => group.Key);
                    foreach (var tier in tiers.SkipLast(1))
                    {
                        var tierIds = tier.Select(pair => pair.Key).ToArray();
                        ordered = ordered.ThenByDescending(p => EF.Parameter(tierIds).Contains(p.Id));
                    }
                }
            }
            IQueryable<Product> Sort<TKey>(System.Linq.Expressions.Expression<Func<Product, TKey>> key, bool descending)
            {
                var sorted = ordered == null
                    ? (descending ? query.OrderByDescending(key) : query.OrderBy(key))
                    : (descending ? ordered.ThenByDescending(key) : ordered.ThenBy(key));
                return sorted.ThenByDescending(s => s.Id);
            }

            switch (searchDto.SortBy)
            {

                case Common.Enumerable.SortEnum.Default:
                case Common.Enumerable.SortEnum.New:
                    query = ordered == null ? query.OrderByDescending(s => s.Id) : ordered.ThenByDescending(s => s.Id);
                    break;
                case Common.Enumerable.SortEnum.Old:
                    query = ordered == null ? query.OrderBy(s => s.Id) : ordered.ThenBy(s => s.Id);
                    break;
                case Common.Enumerable.SortEnum.Name:
                    query = Sort(s => s.Name, true);
                    break;
                case Common.Enumerable.SortEnum.MoreVisit:
                    query = Sort(s => s.VisitCount, true);
                    break;
                case Common.Enumerable.SortEnum.LessVisit:
                    query = Sort(s => s.VisitCount, false);
                    break;
                case Common.Enumerable.SortEnum.Expensive:
                    if (searchDto.ApplyStorePrice && searchDto.StoreId.HasValue)
                    {
                        var sid = searchDto.StoreId.Value;
                        query = Sort(s => s.ProductItems.Where(x => x.StoreId == sid && x.Active && x.SystemActive && !x.Deleted && x.Quantity > 0 && x.Price > 0).Select(x => (long?)x.Price).Min() ?? 0, true);
                    }
                    else
                        query = Sort(s => s.Price, true);
                    break;
                case Common.Enumerable.SortEnum.Inexpensive:
                    if (searchDto.ApplyStorePrice && searchDto.StoreId.HasValue)
                    {
                        var sid = searchDto.StoreId.Value;
                        query = Sort(s => s.ProductItems.Where(x => x.StoreId == sid && x.Active && x.SystemActive && !x.Deleted && x.Quantity > 0 && x.Price > 0).Select(x => (long?)x.Price).Min() ?? long.MaxValue, false);
                    }
                    else
                        query = Sort(s => s.Price, false);
                    break;
                case Common.Enumerable.SortEnum.MoreSell:
                    query = Sort(s => s.SellCount, true);
                    break;
                case Common.Enumerable.SortEnum.LessSell:
                    query = Sort(s => s.SellCount, false);
                    break;
                default:
                    query = ordered == null ? query.OrderByDescending(s => s.Id) : ordered.ThenByDescending(s => s.Id);
                    break;
            }
            return query;
        }
        public ProductSearchDto Search(ProductInputDto baseSearchDto, bool searchItemBarcodes = false)
        {
            ProductSearchMatches matches = null;
            if (baseSearchDto.Available == true && !baseSearchDto.IsAdmin && !searchItemBarcodes
                && (!baseSearchDto.StoreId.HasValue || baseSearchDto.ApplyStorePrice)
                && !string.IsNullOrWhiteSpace(baseSearchDto.Q))
            {
                var catalog = _searchVocabulary?.Catalog;
                if (catalog != null && catalog != ProductSearchCatalog.Empty) matches = catalog.Search(baseSearchDto.Q);
            }
            var products = FilterProducts(baseSearchDto, out var searchPlan, searchItemBarcodes: searchItemBarcodes, matches: matches);
            var total = products.TagWith("Pastil.Product.Search.Count").Count();
            var skip = (baseSearchDto.PageIndex - 1) * baseSearchDto.PageSize;
            var result = new ProductSearchDto(baseSearchDto) { TotalCount = total };
            if (skip < total)
            {
                // Keep the sort narrow even when a card includes large text and several related entities.
                var ids = OrderProducts(products, baseSearchDto, matches)
                    .Skip(skip).Take(baseSearchDto.PageSize).Select(p => p.Id)
                    .TagWith("Pastil.Product.Search.PageIds").ToList();
                if (ids.Count > 0)
                {
                    // Read picture metadata with the seller pictures.
                    var cards = _context.Products.AsNoTracking().IgnoreAutoIncludes()
                        .Include(p => p.Brand)
                        .Include(p => p.DiscountGroup)
                        .Include(p => p.Status)
                        .Include(p => p.Type)
                        .Include(p => p.Category)
                        .Where(p => ids.Contains(p.Id) && !p.Deleted);
                    if (baseSearchDto.Available == true)
                        cards = cards.Where(p => p.Active && p.StatusId != (long)ProductStatusEnum.ProductStatus_Draft);
                    if (baseSearchDto.StoreId.HasValue)
                        cards = FilterByStore(cards, baseSearchDto);
                    if (baseSearchDto.CreateStoreId.HasValue)
                        cards = cards.Where(p => p.StoreId == baseSearchDto.CreateStoreId);

                    var byId = cards.TagWith("Pastil.Product.Search.Cards").ToDictionary(p => p.Id);
                    result.List = ids.Where(byId.ContainsKey).Select(id => mapper.Map<ProductVDto>(byId[id])).ToList();
                }
            }
            if (searchPlan != null && baseSearchDto.Available == true && result.TotalCount > 0)
            {
                result.CorrectedQ = searchPlan.CorrectedQuery;
                result.IgnoredWords = searchPlan.IgnoredWords.Count > 0 ? searchPlan.IgnoredWords.ToArray() : null;
            }
            if (baseSearchDto.ApplyStorePrice) ApplyStorePrices(result.List, baseSearchDto.StoreId);
            MarkExpressShipping(result.List, baseSearchDto.StoreId);
            LoadSellerStoresAndPictures(result.List, includeCardPictures: true, search: matches == null ? null : baseSearchDto);
            if (baseSearchDto.StoreId.HasValue && !baseSearchDto.ApplyStorePrice)
            {
                var availability = Application.Services.ProductSrvs.ProductItemSrv.ProductAvailabilityReader.Read(
                    _context, baseSearchDto.StoreId.Value, result.List.Select(p => p.Id));
                foreach (var row in result.List)
                    if (availability.TryGetValue(row.Id, out var value)) row.Availability = value;
            }
            if (AdminStoreProductCatalog.Enabled(baseSearchDto))
            {
                var scope = FilterProducts(baseSearchDto, out _, applyStoreFilters: false, searchItemBarcodes: searchItemBarcodes);
                result.StoreFilterCounts = AdminStoreProductCatalog.Counts(
                    AdminStoreProductCatalog.States(scope, baseSearchDto.StoreId.Value), baseSearchDto);
                AdminStoreProductCatalog.FillOffers(_context, result, baseSearchDto.StoreId.Value);
            }
            return result;
        }

        private const int RelationMaxTake = 24;
        private const int RelationPoolCap = 4000;

        private IQueryable<ProductCandidate> RelationCandidates(IQueryable<Product> query) =>
            query.Select(p => new ProductCandidate
            {
                Id = p.Id, Name = p.Name, SecondName = p.SecondName, CategoryId = p.CategoryId, BrandId = p.BrandId,
                Price = p.Price, StatusId = p.StatusId, SellCount = p.SellCount, RateAvg = p.RateAvg,
                LeafName = p.Category.Name, ParentCategoryId = p.Category.ParentId, ParentName = p.Category.Parent.Name,
            });

        private IQueryable<Product> RelationBase() =>
            ProductRelationQueries.VisibleProducts(_context.Products.AsNoTracking());

        private Task<List<ProductCandidate>> LoadRelationPoolAsync(ProductCandidate source, bool wide)
        {
            var leafId = source.CategoryId;
            var parentId = source.ParentCategoryId;
            var query = RelationBase().Where(p => p.Id != source.Id);
            if (wide)
            {
                var words = ProductRelationEngine.SpeciesLeafWords(ProductRelationEngine.Profile(source).Species).ToList();
                var w0 = words.Count > 0 ? words[0] : null;
                var w1 = words.Count > 1 ? words[1] : null;
                var w2 = words.Count > 2 ? words[2] : null;
                query = query.Where(p => p.CategoryId == leafId
                    || (parentId != null && p.Category.ParentId == parentId)
                    || (w0 != null && p.Category.Name.Contains(w0))
                    || (w1 != null && p.Category.Name.Contains(w1))
                    || (w2 != null && p.Category.Name.Contains(w2)));
            }
            else
            {
                query = query.Where(p => p.CategoryId == leafId || (parentId != null && p.Category.ParentId == parentId));
            }
            return RelationCandidates(query).Take(RelationPoolCap).ToListAsync();
        }

        private async Task<ProductSimilarVDto> LoadRelationResultAsync(IReadOnlyList<long> ids, IQueryable<Product> products,
            long? storeId = null, ProductRelationKind? kind = null)
        {
            var result = new ProductSimilarVDto();
            if (ids.Count == 0) return result;
            var entities = await products
                .Include(s => s.Category).Include(s => s.Brand).Include(s => s.Status).Include(s => s.Type).Include(s => s.Picture)
                .Where(s => ids.Contains(s.Id)).ToListAsync();
            var ordered = ProductRelationQueries.InRankOrder(ids, entities, kind);
            var list = mapper.Map<List<ProductVDto>>(ordered);
            MarkExpressShipping(list, storeId);
            LoadSellerStoresAndPictures(list);
            result.List = list;
            result.TotalCount = list.Count;
            return result;
        }

        public Task<ProductSimilarVDto> SimilarAsync(long productId, int take) =>
            ProductRelationsAsync(ProductRelationKind.Similar, productId, Math.Clamp(take <= 0 ? 12 : take, 1, RelationMaxTake));

        public Task<ProductSimilarVDto> BoughtTogetherAsync(long productId, int take) =>
            ProductRelationsAsync(ProductRelationKind.BoughtTogether, productId, Math.Clamp(take <= 0 ? 8 : take, 1, RelationMaxTake));

        private async Task<ProductSimilarVDto> ProductRelationsAsync(ProductRelationKind kind, long productId, int take)
        {
            if (productId <= 0) return new ProductSimilarVDto();
            var sourceQuery = ProductRelationQueries.Source(_context.Products.AsNoTracking(), productId, kind);
            if (!_relationIds.TryGet(kind, productId, take, out var ids))
            {
                var source = await RelationCandidates(sourceQuery).FirstOrDefaultAsync();
                if (source == null) return new ProductSimilarVDto();
                ids = await _relationIds.GetOrCreateAsync(kind, productId, take, () => RankRelationIdsAsync(kind, source, take));
            }
            // اعتبار محصول مبدأ در همان کوئری خواندن کارت‌ها بررسی می‌شود.
            var products = RelationBase().Where(p => sourceQuery.Any());
            return await LoadRelationResultAsync(ids, products, kind: kind);
        }

        private async Task<List<long>> RankRelationIdsAsync(ProductRelationKind kind, ProductCandidate source, int take)
        {
            if (kind == ProductRelationKind.Similar)
            {
                var similarPool = await LoadRelationPoolAsync(source, wide: false);
                return ProductRelationEngine.Similar(source, similarPool, take);
            }

            var ids = await ProductRelationQueries.CuratedIds(_context.ProductRelates.AsNoTracking(), RelationBase(), source.Id, take).ToListAsync();
            if (ids.Count == take || source.CategoryId == null) return ids;

            var pool = await LoadRelationPoolAsync(source, wide: true);
            if (pool.Count == 0) return ids;
            var coPurchase = await LoadCoPurchaseAsync(new List<long> { source.Id });
            var smart = ProductRelationEngine.BoughtTogether(source, pool, coPurchase, take);
            return ids.Union(smart).Take(take).ToList();
        }

        private async Task<Dictionary<long, int>> LoadCoPurchaseAsync(List<long> productIds)
        {
            if (productIds.Count == 0) return new Dictionary<long, int>();
            return await ProductRelationQueries.CoPurchaseCounts(_context.ProductOrderItems.AsNoTracking(), productIds)
                .ToDictionaryAsync(row => row.ProductId, row => row.OrderCount);
        }

        public async Task<CartSuggestionsVDto> CartSuggestionsAsync(long? userId, string uniqueId, long? storeId, int take)
        {
            take = Math.Clamp(take <= 0 ? 6 : take, 1, 12);
            var empty = new CartSuggestionsVDto();
            if (!userId.HasValue && string.IsNullOrWhiteSpace(uniqueId)) return empty;

            var rows = await _context.CartItems.AsNoTracking()
                .Where(i => userId.HasValue ? i.CartStore.Cart.UserId == userId : i.CartStore.Cart.UniqueId == uniqueId)
                .Select(i => new { i.ProductItem.ProductId, i.CartStore.StoreId }).Distinct().Take(100).ToListAsync();
            var allIds = rows.Select(r => r.ProductId).Distinct().ToList();
            var productIds = storeId.HasValue && storeId.Value > 0
                ? rows.Where(r => r.StoreId == storeId.Value).Select(r => r.ProductId).Distinct().ToList()
                : allIds;
            if (productIds.Count == 0) return empty;

            var cartAll = await RelationCandidates(_context.Products.AsNoTracking().Where(p => allIds.Contains(p.Id) && !p.Deleted && p.CategoryId != null)).ToListAsync();
            var cart = cartAll.Where(c => productIds.Contains(c.Id)).ToList();
            if (cart.Count == 0) return empty;

            var parentIds = cart.Where(c => c.ParentCategoryId.HasValue).Select(c => c.ParentCategoryId.Value).Distinct().ToList();
            var species = cart.Aggregate(PetSpecies.None, (acc, c) => acc | ProductRelationEngine.Profile(c).Species);
            var words = ProductRelationEngine.SpeciesLeafWords(species).Take(4).ToList();
            var w0 = words.Count > 0 ? words[0] : null;
            var w1 = words.Count > 1 ? words[1] : null;
            var w2 = words.Count > 2 ? words[2] : null;
            var w3 = words.Count > 3 ? words[3] : null;
            var poolQuery = RelationBase().Where(p => !allIds.Contains(p.Id)
                && ((p.Category.ParentId != null && parentIds.Contains(p.Category.ParentId.Value))
                    || (w0 != null && p.Category.Name.Contains(w0)) || (w1 != null && p.Category.Name.Contains(w1))
                    || (w2 != null && p.Category.Name.Contains(w2)) || (w3 != null && p.Category.Name.Contains(w3))));
            if (storeId.HasValue && storeId.Value > 0)
            {
                var sid = storeId.Value;
                poolQuery = poolQuery.Where(p => p.ProductItems.Any(x => x.StoreId == sid && x.Active && x.SystemActive && !x.Deleted && x.Quantity > 0
                    && x.Store.Active && !x.Store.Deleted));
            }
            var pool = await RelationCandidates(poolQuery).Take(RelationPoolCap).ToListAsync();

            var coPurchase = await LoadCoPurchaseAsync(productIds);
            var picks = ProductRelationEngine.CartSuggestions(cart, pool, coPurchase, take, cartAll);
            if (picks.Count == 0) return empty;

            var loaded = await LoadRelationResultAsync(picks.Select(x => x.ProductId).ToList(), _context.Products.AsNoTracking(), storeId);
            var cartNames = cart.ToDictionary(c => c.Id, c => c.Name);
            var kindByProduct = picks.ToDictionary(x => x.ProductId);
            var result = new CartSuggestionsVDto { List = loaded.List, TotalCount = loaded.TotalCount };
            foreach (var product in loaded.List)
            {
                var pick = kindByProduct[product.Id];
                result.Reasons.Add(new CartSuggestionReasonVDto
                {
                    ProductId = product.Id, Kind = pick.Kind, ForProductId = pick.ForProductId,
                    ForProductName = cartNames.TryGetValue(pick.ForProductId, out var n) ? n : null,
                });
            }
            return result;
        }

        private void ApplyStorePrices(List<ProductVDto> list, long? storeId)
        {
            if (!storeId.HasValue || list == null || list.Count == 0)
                return;
            var sid = storeId.Value;
            var ids = list.Select(item => item.Id).ToList();
            var rows = _context.ProductItems.AsNoTracking()
                .Where(i => ids.Contains(i.ProductId) && i.StoreId == sid && i.Active && i.SystemActive && !i.Deleted && i.Quantity > 0 && i.Price > 0)
                .Select(i => new { i.ProductId, i.Id, i.Price, i.BasePrice, i.DiscountPercent, i.DiscountGroupId, i.DiscountEndDate })
                .TagWith("Pastil.Product.StorePrices")
                .ToList();
            var best = rows.GroupBy(r => r.ProductId).ToDictionary(g => g.Key, g => g.OrderBy(r => r.Price).ThenBy(r => r.Id).First());
            foreach (var item in list)
            {
                if (best.TryGetValue(item.Id, out var row))
                {
                    item.Price = row.Price;
                    item.BasePrice = row.BasePrice;
                    item.DiscountPercent = row.DiscountPercent;
                    item.DiscountGroupId = row.DiscountGroupId;
                    item.DiscountEndDate = row.DiscountEndDate;
                    item.StoreItemAvailable = true;
                }
                else
                {
                    item.Price = 0;
                    item.BasePrice = 0;
                    item.DiscountPercent = 0;
                    item.DiscountGroupId = null;
                    item.DiscountEndDate = null;
                    item.StoreItemAvailable = false;
                }
            }
        }

        private void LoadSellerStoresAndPictures(List<ProductVDto> list, bool includeCardPictures = false, ProductInputDto search = null)
        {
            if (list == null || list.Count == 0)
                return;
            var ids = list.Select(item => item.Id).ToList();
            var items = _context.ProductItems.AsNoTracking()
                .Where(item => ids.Contains(item.ProductId) && item.Active && item.SystemActive && !item.Deleted && item.Quantity > 0);
            if (search != null) items = items.Where(item => item.Price > 0);
            var offers = items
                .GroupBy(item => new { item.ProductId, item.StoreId })
                .Select(group => new { group.Key.ProductId, group.Key.StoreId, MinPrice = group.Min(x => x.Price) });
            var stores = _context.Stores.AsNoTracking().Where(store => store.Active && !store.Deleted);
            var rows = (from offer in offers
                        join store in stores on offer.StoreId equals store.Id
                        select new { offer.ProductId, offer.StoreId, store.Name, store.PictureId, offer.MinPrice })
                .TagWith("Pastil.Product.SellerStores").ToList();
            if (rows.Count == 0 && !includeCardPictures)
                return;
            var byProduct = rows.ToLookup(row => row.ProductId);
            var selected = byProduct.ToDictionary(group => group.Key,
                group => group.OrderBy(row => row.MinPrice).ThenBy(row => row.StoreId).Take(3).ToList());
            var referencedPictures = selected.Values.SelectMany(sellers => sellers).Select(row => row.PictureId);
            if (includeCardPictures)
            {
                referencedPictures = referencedPictures.Concat(list.SelectMany(product => new[]
                {
                    product.PictureId, product.Brand?.IconId, product.Brand?.PictureId,
                    product.Category?.IconId, product.Category?.PictureId,
                }));
            }
            var pictureIds = referencedPictures.Where(id => id.HasValue).Select(id => id.Value).Distinct().ToList();
            var pictures = pictureIds.Count == 0
                ? new Dictionary<long, PictureVDto>()
                : _context.Pictures.AsNoTracking().Where(picture => pictureIds.Contains(picture.Id))
                    .TagWith("Pastil.Product.CardAndSellerPictures").ToList()
                    .ToDictionary(picture => picture.Id, picture => mapper.Map<PictureVDto>(picture));
            PictureVDto FindPicture(long? id) =>
                id.HasValue && pictures.TryGetValue(id.Value, out var picture) ? picture : null;

            foreach (var item in list)
            {
                if (search != null)
                {
                    var hasOffer = byProduct[item.Id].Any(row => !search.StoreId.HasValue || row.StoreId == search.StoreId);
                    item.Availability = new ProductAvailabilityDto
                    {
                        HasStoreImage = item.PictureId.HasValue,
                        IsAvailable = item.StatusId == (long)ProductStatusEnum.ProductStatus_Available
                            && item.Price > 0 && item.PictureId.HasValue && hasOffer
                    };
                }
                if (includeCardPictures)
                {
                    item.Picture = FindPicture(item.PictureId);
                    if (item.Brand != null)
                    {
                        item.Brand.Icon = FindPicture(item.Brand.IconId);
                        item.Brand.Picture = FindPicture(item.Brand.PictureId);
                    }
                    if (item.Category != null)
                    {
                        item.Category.Icon = FindPicture(item.Category.IconId);
                        item.Category.Picture = FindPicture(item.Category.PictureId);
                    }
                }
                if (!selected.TryGetValue(item.Id, out var sellers))
                    continue;
                item.SellerStoreCount = byProduct[item.Id].Count();
                item.SellerStores = sellers.Select(row => new ProductSellerStoreVDto
                {
                    Id = row.StoreId,
                    Name = row.Name,
                    Picture = FindPicture(row.PictureId),
                }).ToList();
            }
        }

        private void MarkExpressShipping(List<ProductVDto> list, long? storeId)
        {
            if (list == null || list.Count == 0)
                return;
            var ids = list.Select(item => item.Id).ToList();
            var expressStoreIds = _workingHourService.ExpressAvailableStoreIds(DateTime.UtcNow);
            var express = _context.ProductItems.AsNoTracking()
                .Where(item => ids.Contains(item.ProductId) && item.Active && item.SystemActive && !item.Deleted && item.Quantity > 0
                               && item.Price > 0 && (storeId == null || storeId <= 0 || item.StoreId == storeId)
                               && expressStoreIds.Contains(item.StoreId))
                .Select(item => item.ProductId)
                .Distinct()
                .TagWith("Pastil.Product.ExpressShipping")
                .ToHashSet();
            foreach (var item in list)
                item.ExpressShipping = express.Contains(item.Id);
        }
        public async Task<BaseResultDto<ProductDto>> FindAsyncDto(long id, long? storeId = null)
        {
            var item = await _context.Products.Include(s => s.ProductPictures).ThenInclude(s => s.Picture).Include(s => s.Categories).Include(s => s.Picture).SingleOrDefaultAsync(s => s.Id == id);
            if (item != null)
            {
                if (storeId != null)
                {
                    if (item.StoreId != storeId || item.StatusId != (long)ProductStatusEnum.ProductStatus_Draft)
                    {
                        return new BaseResultDto<ProductDto>(false, val: Resource.Notification.AccessDenied, null);

                    }
                }
                return new BaseResultDto<ProductDto>(true, mapper.Map<ProductDto>(item));

            }
            return new BaseResultDto<ProductDto>(false, null);
        }
        public Task<BaseResultDto<ProductDto>> InsertAsyncDto(ProductDto dto)
            => InsertAsyncDto(dto, null);

        public async Task<BaseResultDto<ProductDto>> InsertAsyncDto(ProductDto dto, Func<long, Task> beforeCommit)
        {
            ProductDto saved;
            try
            {
                await using var transaction = await _context.BeginTransactionAsync();
                var validation = ModelHelper<ProductDto>.ModelErrors(dto);
                if (!validation.IsSuccess)
                    return validation;

                if (dto.Variety2Id.HasValue && !dto.VarietyId.HasValue)
                    return new BaseResultDto<ProductDto>(false, Resource.Notification.PleaseSpecifyFirstVariationValue, dto);
                if (dto.VarietyId.HasValue && dto.VarietyId == dto.Variety2Id)
                    return new BaseResultDto<ProductDto>(false, Resource.Notification.VarietiesShouldBeDifferent, dto);

                var item = mapper.Map<Product>(dto);
                item.VarietyId = dto.VarietyId;
                item.Variety2Id = dto.Variety2Id;
                item.CreateDate = DateTime.Now;
                item.UpdateDate = DateTime.Now;
                await _context.Products.AddAsync(item);
                await _context.SaveChangesAsync();

                dto.CategoryIds ??= new List<long>();
                if (dto.CategoryId.HasValue)
                {
                    var parents = await _categoryService.GetAllParents(dto.CategoryId.Value);
                    foreach (var parent in parents)
                        dto.CategoryIds.Add(parent.Id);
                }
                if (dto.CategoryIds.Count > 0)
                {
                    dto.CategoryIds = dto.CategoryIds.Distinct().ToList();
                    await _productCategoryService.InsertOrUpdateAsync(item, dto.CategoryIds);
                }

                await _context.SaveChangesAsync();
                if (beforeCommit != null)
                    await beforeCommit(item.Id);
                saved = mapper.Map<ProductDto>(item);
                await transaction.CommitAsync();
            }
            catch (Exception ex)
            {
                return new BaseResultDto<ProductDto>(isSuccess: false, val: ex.ToClientMessage(), data: dto);
            }

            await RefreshPriceAfterCatalogSaveAsync(saved.Id);
            return new BaseResultDto<ProductDto>(true, saved);
        }

        public async Task<BaseResultDto> UpdateDtoAsync(ProductDto dto, long? storeId = null)
        {
            ProductDto saved;
            try
            {
                await using var transaction = await _context.BeginTransactionAsync();
                var validation = ModelHelper<ProductDto>.ModelErrors(dto);
                if (!validation.IsSuccess)
                    return validation;

                var item = await _context.Products.Include(s => s.Categories).Include(s => s.ProductPictures)
                    .AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id);
                if (item == null)
                    return new BaseResultDto(false, Resource.Notification.InvalidData);

                var sellerEdit = storeId.HasValue;
                if (sellerEdit && (item.StoreId != storeId || item.StatusId != (long)ProductStatusEnum.ProductStatus_Draft))
                    return new BaseResultDto<ProductDto>(false, val: Resource.Notification.AccessDenied, null);

                var keepStoreId = item.StoreId;
                var keepStatusId = item.StatusId;
                var keepSellCount = item.SellCount;
                var keepVisitCount = item.VisitCount;
                var keepRateAvg = item.RateAvg;
                var keepRateCount = item.RateCount;
                var keepAdminDescription = item.AdminDescription;
                mapper.Map(dto, item);
                if (sellerEdit)
                {
                    item.StoreId = keepStoreId;
                    item.StatusId = keepStatusId;
                    item.SellCount = keepSellCount;
                    item.VisitCount = keepVisitCount;
                    item.RateAvg = keepRateAvg;
                    item.RateCount = keepRateCount;
                    item.AdminDescription = keepAdminDescription;
                }

                item.UpdateDate = DateTime.Now;
                _context.Products.Update(item);
                await _context.SaveChangesAsync();

                dto.CategoryIds ??= new List<long>();
                if (dto.CategoryId.HasValue)
                {
                    var parents = await _categoryService.GetAllParents(dto.CategoryId.Value);
                    foreach (var parent in parents)
                        dto.CategoryIds.Add(parent.Id);
                }
                dto.CategoryIds = dto.CategoryIds.Distinct().ToList();
                await _productCategoryService.InsertOrUpdateAsync(item, dto.CategoryIds);

                _productPictureService.InsertOrUpdate(item, dto.ProductPictures);

                await _context.SaveChangesAsync();
                saved = mapper.Map<ProductDto>(item);
                await transaction.CommitAsync();
            }
            catch (Exception ex)
            {
                return new BaseResultDto(isSuccess: false, val: ex.ToClientMessage());
            }

            await RefreshPriceAfterCatalogSaveAsync(saved.Id);
            return new BaseResultDto<ProductDto>(true, saved);
        }

        public BaseResultDto DeleteDto(long id)
        {
            try
            {
                var item = _context.Products.Find(id);
                item.Deleted = true;
                _context.Products.Update(item);
                _context.SaveChanges();
                return new BaseResultDto(true);
            }
            catch (Exception ex)
            {
                return new BaseResultDto(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex));
            }
        }
        public async Task<BaseResultDto<ProductVDto>> FindAsyncVDto(long id, bool visit = true)
        {
            var item = await _context.Products.Include(s => s.Category).Include(s => s.Status).Include(s => s.Brand).Include(s => s.Picture).Include(s => s.ProductFiles).Include(s => s.Category).ThenInclude(s => s.Parent).ThenInclude(s => s.Parent).ThenInclude(s => s.Parent).ThenInclude(s => s.Parent).SingleOrDefaultAsync(s => s.Id == id && s.Active && s.Deleted != true);
            if (item != null)
            {
                if (visit)
                {
                    item.VisitCount++;
                    _context.Products.Update(item);
                    await _context.SaveChangesAsync();
                }
                return new BaseResultDto<ProductVDto>(true, mapper.Map<ProductVDto>(item));
            }
            return new BaseResultDto<ProductVDto>(false, mapper.Map<ProductVDto>(item));
        }
        public async Task<Product> GetByIdAsync(long id)
        {
            return await _context.Products.AsTracking().Include(s => s.Variety).Include(s => s.Type).Include(s => s.Status).FirstOrDefaultAsync(s => s.Id == id && s.Deleted == false);
        }
        public async Task IncreaseSellCountAsync(ProductOrder order)
        {
            var productIds = new List<long>();
            foreach (var itemStore in order.ProductOrderStores)
            {
                foreach (var item in itemStore.ProductOrderItems)
                {
                    try
                    {
                        var count = item.Count;
                        var productItemId = item.ProductItemId;
                        var productId = item.ProductItem.ProductId;
                        await _context.ProductItems
                            .Where(p => p.Id == productItemId)
                            .ExecuteUpdateAsync(setters => setters.SetProperty(
                                p => p.Quantity,
                                p => p.Quantity >= count ? p.Quantity - count : 0));
                        await _context.Products
                            .Where(p => p.Id == productId)
                            .ExecuteUpdateAsync(setters => setters.SetProperty(
                                p => p.SellCount,
                                p => p.SellCount + count));
                        productIds.Add(productId);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Trace.TraceError(
                            "IncreaseSellCount failed for order {0}, productItem {1}: {2}",
                            order.Id, item.ProductItemId, ex);
                    }
                }
            }

            if (productIds.Count == 0)
                return;

            try
            {
                string productIdsString = string.Join(",", productIds.Distinct());
                await UpdateProductPriceAsync(ProductUpdateTypeEnum.Product, productIdsString);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError(
                    "UpdateProductPrice after order {0} failed: {1}", order.Id, ex);
            }
        }
        public BaseResultDto GetSiteMap()
        {
            string sqlQuery = "SELECT p.Id, p.Name, p.Slug, p.UpdateDate, c.Label As CategoryName FROM Products p LEFT JOIN Categories c ON p.CategoryId = c.Id WHERE p.Active = 1 and p.Deleted=0";
            var connection = new SqlConnection(connectionString);
            var posts = connection.Query<ProductSiteMapDto>(sqlQuery).ToList();
            return new BaseResultDto<List<ProductSiteMapDto>>(true, posts);
        }
        public async Task UpdateProductPriceAsync(ProductUpdateTypeEnum productUpdateType, string Id)
        {
            var transaction = _context.CurrentTransaction?.GetDbTransaction();
            using var separateConnection = transaction == null ? new SqlConnection(connectionString) : null;
            var connection = transaction?.Connection ?? separateConnection;
            await connection.ExecuteAsync("dbo.UpdateProductItemDiscount",
                new { FilterType = productUpdateType.ToString(), FilterIds = Id }, transaction: transaction,
                commandType: CommandType.StoredProcedure);
        }

        private async Task RefreshPriceAfterCatalogSaveAsync(long productId)
        {
            try
            {
                await UpdateProductPriceAsync(ProductUpdateTypeEnum.Product, productId.ToString());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Product {ProductId} was saved but recalculating its prices and discounts failed.", productId);
            }
        }
        public async Task<List<SearchProductDto>> SearchMinAsync(SearchRequestDto request, CancellationToken cancellationToken = default)
        {
            var matches = request.ProductMatches ?? _searchVocabulary.Catalog.Search(request.Q, exact: !request.EnableFuzzy);
            if (matches.Scores.Count == 0) return [];

            using var connection = new SqlConnection(connectionString);
            var parameters = new
            {
                ProductCount = SearchQueryHelper.CandidateCount(request.ProductCount),
                request.ProductNotId,
                Available = (long)ProductStatusEnum.ProductStatus_Available,
                Scores = System.Text.Json.JsonSerializer.Serialize(matches.Scores)
            };

            const string query = @"
SELECT TOP(@ProductCount)
    p.Id, p.UpdateDate, pi.UpdateDate AS ProductItemUpdateDate, p.Name, p.SecondName,
    pi.BasePrice, pi.Price, pi.DiscountPercent, pi.StoreId, pi.StoreName,
    picture.Id AS PictureId, picture.UpdateDate,
    picture.Url + '/' + picture.Name AS Url, picture.Url AS BaseUrl,
    picture.Name, picture.GuidName, picture.Extension,
    c.Label AS CategoryName, ISNULL(br.Name, '') AS BrandName
FROM OPENJSON(@Scores) AS hit
INNER JOIN Products p ON p.Id = CONVERT(bigint, hit.[key])
CROSS APPLY (
    SELECT TOP 1 i.UpdateDate, i.BasePrice, i.Price, i.DiscountPercent, i.StoreId, st.Name AS StoreName
    FROM ProductItems i
    INNER JOIN Stores st ON st.Id = i.StoreId AND st.Active = 1 AND st.Deleted = 0
    WHERE i.ProductId = p.Id AND i.Active = 1 AND i.SystemActive = 1 AND i.Deleted = 0
      AND i.Quantity > 0 AND i.Price > 0
    ORDER BY i.Price, i.Quantity DESC, i.Id
) pi
LEFT JOIN Pictures picture ON p.PictureId = picture.Id
LEFT JOIN Categories c ON p.CategoryId = c.Id
LEFT JOIN Brands br ON p.BrandId = br.Id
WHERE p.Active = 1 AND p.Deleted = 0 AND p.StatusId = @Available AND p.Price > 0 AND p.PictureId IS NOT NULL
    AND p.Id != @ProductNotId
ORDER BY CONVERT(int, hit.[value]) DESC, p.SellCount DESC, p.Id DESC;";

            var command = new CommandDefinition(query, parameters, commandTimeout: 8, cancellationToken: cancellationToken);
            var result = await connection.QueryAsync<SearchProductDto, PictureVDto, string, string, SearchProductDto>(
                command,
                (product, picture, categoryName, brandName) =>
                {
                    product.Picture = picture;
                    product.CategoryName = categoryName;
                    product.BrandName = brandName;
                    return product;
                },
                splitOn: "PictureId,CategoryName,BrandName"
            );

            return result.ToList();
        }

        public async Task<List<long>> SearchCatalogProductIdsAsync(SearchRequestDto request, CancellationToken cancellationToken = default, long? currentStoreId = null)
        {
            using var connection = new SqlConnection(connectionString);

            var parameters = new
            {
                ProductCount = SearchQueryHelper.CandidateCount(request.ProductCount),
                ProductNotId = request.ProductNotId,
                Query = request.Q,
                SearchTerms = string.Join(" ", request.SearchTerms),
                StoreId = currentStoreId,
                DraftStatusId = (long)ProductStatusEnum.ProductStatus_Draft
            };

            var query = @"
DECLARE @Keywords TABLE (Keyword NVARCHAR(255));

INSERT INTO @Keywords (Keyword)
SELECT value
FROM STRING_SPLIT(@SearchTerms, ' ')
WHERE LEN(value) >= 2;

SELECT TOP(@ProductCount)
    p.Id,
    (
        -- مجموع «طول» کلمه‌های جورشده، نه تعدادشان: کلمهٔ تخصصی («پرشین»، نام کامل) وزن بیشتری از کلمهٔ
        -- عمومی («غذای»، «مدل») و دوحرفی‌های فازی دارد؛ وگرنه در کاتالوگ ده‌ها هزارتایی همه‌چیز هم‌امتیاز می‌شود.
        SELECT ISNULL(SUM(LEN(k.Keyword)), 0)
        FROM @Keywords k
        WHERE p.Name COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
           OR ISNULL(p.SecondName, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
           OR ISNULL(br.Name, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
           OR ISNULL(br.SecondName, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
           OR ISNULL(c.Name, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
           OR ISNULL(p.ProductLabel, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
    ) AS MatchScore
FROM Products p
LEFT JOIN Categories c ON p.CategoryId = c.Id
LEFT JOIN Brands br ON p.BrandId = br.Id
WHERE
    p.Active = 1
    AND p.Deleted = 0
    AND (p.Id != @ProductNotId OR @ProductNotId IS NULL)
    AND (@StoreId IS NULL OR p.StatusId <> @DraftStatusId OR p.StoreId = @StoreId)
    AND (
        p.Name COLLATE Persian_100_CI_AS LIKE '%' + @Query + '%'
        OR ISNULL(p.SecondName, '') COLLATE Persian_100_CI_AS LIKE '%' + @Query + '%'
        OR ISNULL(br.Name, '') COLLATE Persian_100_CI_AS LIKE '%' + @Query + '%'
        OR ISNULL(br.SecondName, '') COLLATE Persian_100_CI_AS LIKE '%' + @Query + '%'
        OR ISNULL(c.Name, '') COLLATE Persian_100_CI_AS LIKE '%' + @Query + '%'
        OR ISNULL(p.ProductLabel, '') COLLATE Persian_100_CI_AS LIKE '%' + @Query + '%'
        OR EXISTS (
            SELECT 1
            FROM @Keywords k
            WHERE p.Name COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
               OR ISNULL(p.SecondName, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
               OR ISNULL(br.Name, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
               OR ISNULL(br.SecondName, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
               OR ISNULL(c.Name, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
               OR ISNULL(p.ProductLabel, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
        )
    )
-- عمداً p.StatusId در مرتب‌سازی نیست: در کاتالوگ، محصول فقط وقتی «موجود» می‌شود که یک فروشگاه آن را به
-- فروشگاه خودش اضافه کرده باشد؛ هدف این جست‌وجو دقیقاً پیدا کردن محصولاتی است که هنوز هیچ فروشگاهی ندارند.
ORDER BY MatchScore DESC, p.Id;";

            var command = new CommandDefinition(query, parameters, commandTimeout: 8, cancellationToken: cancellationToken);
            var result = await connection.QueryAsync<long>(command);
            return result.ToList();
        }

        public async Task<List<CatalogShortlistItemDto>> SearchCatalogShortlistAsync(
            IReadOnlyCollection<string> searchTerms,
            int shortlistSize,
            CancellationToken cancellationToken = default,
            long? currentStoreId = null)
        {
            var terms = (searchTerms ?? Array.Empty<string>())
                .Where(term => !string.IsNullOrWhiteSpace(term) && term.Trim().Length >= 2)
                .Select(term => term.Trim())
                .Distinct()
                .OrderByDescending(term => term.Length)
                .Take(MaxBatchSearchTerms)
                .ToList();

            if (terms.Count == 0)
                return new List<CatalogShortlistItemDto>();

            using var connection = new SqlConnection(connectionString);

            var parameters = new
            {
                ProductCount = Math.Clamp(shortlistSize, 1, 500),
                SearchTerms = string.Join(" ", terms),
                StoreId = currentStoreId,
                DraftStatusId = (long)ProductStatusEnum.ProductStatus_Draft
            };

            var query = @"
DECLARE @Keywords TABLE (Keyword NVARCHAR(255) PRIMARY KEY);

INSERT INTO @Keywords (Keyword)
SELECT DISTINCT value
FROM STRING_SPLIT(@SearchTerms, ' ')
WHERE LEN(value) >= 2;

SELECT TOP(@ProductCount)
    scored.Id,
    scored.Name,
    scored.BrandName
FROM (
    SELECT
        p.Id,
        p.Name,
        ISNULL(br.Name, '') AS BrandName,
        (
            SELECT ISNULL(SUM(LEN(k.Keyword)), 0)
            FROM @Keywords k
            WHERE p.Name COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
               OR ISNULL(p.SecondName, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
               OR ISNULL(br.Name, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
               OR ISNULL(br.SecondName, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
               OR ISNULL(p.ProductLabel, '') COLLATE Persian_100_CI_AS LIKE '%' + k.Keyword + '%'
        ) AS MatchScore
    FROM Products p
    LEFT JOIN Brands br ON p.BrandId = br.Id
    WHERE
        p.Active = 1
        AND p.Deleted = 0
        -- پیش‌نویسِ تأییدنشدهٔ فروشگاه‌های دیگر به این فروشنده پیشنهاد نمی‌شود؛ پیش‌نویس خودش بله.
        AND (@StoreId IS NULL OR p.StatusId <> @DraftStatusId OR p.StoreId = @StoreId)
) AS scored
WHERE scored.MatchScore > 0
ORDER BY scored.MatchScore DESC, scored.Id;";

            var command = new CommandDefinition(query, parameters, commandTimeout: 15, cancellationToken: cancellationToken);
            var result = await connection.QueryAsync<CatalogShortlistItemDto>(command);
            return result.ToList();
        }

        public async Task<BaseResultDto<ProductDto>> DuplicateAsyncDto(ProductDuplicateDto productDuplicateDto)
        {
            var orgProduct = await _context.Products.Include(s => s.ProductPictures).Include(s => s.Categories).Include(s => s.Picture).Include(s => s.ProductFeatureValues).SingleOrDefaultAsync(s => s.Id == productDuplicateDto.ProductId);

            if (orgProduct == null)
            {
                return new BaseResultDto<ProductDto>(false, mapper.Map<ProductDto>(productDuplicateDto));
            }

            using var transaction = await _context.BeginTransactionAsync();
            var newProduct = new Product()
            {
                StoreId = productDuplicateDto.StoreId,
                Name = orgProduct.Name,
                ProductLabel = orgProduct.ProductLabel,
                SecondName = orgProduct.SecondName,
                CategoryId = orgProduct.CategoryId,
                BrandId = orgProduct.BrandId,
                Summary = orgProduct.Summary,
                Description = orgProduct.Description,
                Price = orgProduct.Price,
                BasePrice = orgProduct.BasePrice,
                CreateDate = DateTime.Now,
                UpdateDate = DateTime.Now,
                StatusId = orgProduct.StatusId,
                TypeId = orgProduct.TypeId,
                VarietyId = orgProduct.VarietyId,
                Variety2Id = orgProduct.Variety2Id,
                SeoNoIndex = orgProduct.SeoNoIndex,
                SeoNoFollow = orgProduct.SeoNoFollow,
                Active = orgProduct.Active,
                SeoH1 = orgProduct.SeoH1,
                SeoMinDescription = orgProduct.SeoMinDescription,
                SeoDescription = orgProduct.SeoDescription,
                SeoTitle = orgProduct.SeoTitle,
                SeoPictureAlt = orgProduct.SeoPictureAlt,
                SeoUrlText = orgProduct.SeoUrlText,
                SeoCanonical = orgProduct.SeoCanonical,
                SellLimitCount = orgProduct.SellLimitCount,
                DiscountGroup = orgProduct.DiscountGroup,
                DiscountEndDate = orgProduct.DiscountEndDate,
                DiscountPercent = orgProduct.DiscountPercent,
                CodeValue = productDuplicateDto.CodeValue,
            };
            if (productDuplicateDto.DuplicatePicture)
            {
                newProduct.PictureId = orgProduct.PictureId;
            }
            if (productDuplicateDto.DuplicateProductPictures)
            {
                newProduct.ProductPictures = new List<ProductPicture>();

                foreach (var pp in orgProduct.ProductPictures)
                {
                    var newProductPicure = new ProductPicture();

                    newProductPicure.PictureId = pp.PictureId;
                    newProductPicure.Label = pp.Label;
                    newProduct.ProductPictures.Add(newProductPicure);

                }
            }
            if (productDuplicateDto.DuplicateProductFeatureValues)
            {
                newProduct.ProductFeatureValues = new List<ProductFeatureValue>();
                foreach (var pp in orgProduct.ProductFeatureValues)
                {
                    var newfeatureValue = new ProductFeatureValue();

                    newfeatureValue.FeatureId = pp.FeatureId;
                    newfeatureValue.FeatureItemId = pp?.FeatureItemId;
                    newfeatureValue.Name = pp?.Name;
                    newProduct.ProductFeatureValues.Add(newfeatureValue);
                }
            }
            await _context.Products.AddAsync(newProduct);
            await _context.SaveChangesAsync();

            var categoryIds = orgProduct.Categories.Select(c => c.Id).ToList();
            if (categoryIds.Any())
            {
                await _productCategoryService.InsertOrUpdateAsync(newProduct, categoryIds);
            }

            await transaction.CommitAsync();

            return new BaseResultDto<ProductDto>(true, mapper.Map<ProductDto>(newProduct));
        }
        public async Task<BaseResultDto> ChangeProductVarietiesAsync(ProductDto product)
        {
            if (product.Variety2Id != null && product.VarietyId == null)
            {
                return new BaseResultDto(false, Resource.Notification.PleaseSpecifyFirstVariationValue);
            }
            if (product.VarietyId.HasValue && (product.VarietyId == product.Variety2Id))
            {
                return new BaseResultDto(false, Resource.Notification.VarietiesShouldBeDifferent);
            }
            var productEntity = await _context.Products.FindAsync(product.Id);
            if (productEntity != null)
            {
                if (product.VarietyId != productEntity.VarietyId || product.Variety2Id != productEntity.Variety2Id)
                {
                    var hasItemsUsingVarieties = await _context.ProductItems.AsNoTracking()
                        .AnyAsync(i => i.ProductId == product.Id && !i.Deleted && (i.VarietyItemId != null || i.VarietyItem2Id != null));
                    if (Application.Services.ProductSrvs.ProductItemSrv.ProductVarietyRules.ChangeIsBlocked(
                            productEntity.VarietyId, productEntity.Variety2Id, product.VarietyId, product.Variety2Id, hasItemsUsingVarieties))
                        return new BaseResultDto(false, Resource.Notification.ProductVarietyInUseCannotBeChanged);

                    await using (var transaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted))
                    {
                        productEntity.VarietyId = product.VarietyId;
                        productEntity.Variety2Id = product.Variety2Id;
                        _context.Products.Update(productEntity);
                        await _context.SaveChangesAsync();
                        await _context.ProductItems.Where(s => s.ProductId == product.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.Deleted, true).SetProperty(a => a.Active, false).SetProperty(a => a.SystemActive, false));
                        await transaction.CommitAsync();
                    }

                    try
                    {
                        await UpdateProductPriceAsync(ProductUpdateTypeEnum.Product, product.Id.ToString());
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Trace.TraceError("Price recalculation after variety change failed for product {0}: {1}", product.Id, ex);
                    }
                    return new BaseResultDto(true, Resource.Notification.SuccessfullyCompletedPreviousVariationsWereRemoved);
                }

                return new BaseResultDto(true, Resource.Notification.NoVarietyChangeNeeded);
            }
            return new BaseResultDto(false, Resource.Notification.Unsuccess);

        }
    }
}
