using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Services.CommonSrv.SearchSrv.Dto;
using Application.Services.ProductSrv.Dto;
using Application.Services.ProductSrvs.ProductSrv.Dto;
using Entities.Entities;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;

namespace Application.Services.ProductSrvs.ProductSrv.Iface
{
    public interface IProductService
    {
        Task<BaseResultDto<ProductDto>> FindAsyncDto(long id, long? storeId = null);
        Task<BaseResultDto<ProductVDto>> FindAsyncVDto(long id, bool visit);
        Task<BaseResultDto<ProductDto>> InsertAsyncDto(ProductDto dto);
        Task<BaseResultDto<ProductDto>> InsertAsyncDto(ProductDto dto, Func<long, Task> beforeCommit);
        ProductSearchDto Search(ProductInputDto baseSearchDto, bool searchItemBarcodes = false);
        Task<List<SearchProductDto>> SearchMinAsync(SearchRequestDto request, CancellationToken cancellationToken = default);
        Task<List<long>> SearchCatalogProductIdsAsync(SearchRequestDto request, CancellationToken cancellationToken = default, long? currentStoreId = null);
        Task<List<CatalogShortlistItemDto>> SearchCatalogShortlistAsync(IReadOnlyCollection<string> searchTerms, int shortlistSize, CancellationToken cancellationToken = default, long? currentStoreId = null);
        Task<BaseResultDto> UpdateDtoAsync(ProductDto dto, long? storeId = null);
        BaseResultDto DeleteDto(long id);
        Task<Product> GetByIdAsync(long id);
        Task IncreaseSellCountAsync(ProductOrder order);
        BaseResultDto GetSiteMap();
        Task UpdateProductPriceAsync(ProductUpdateTypeEnum productUpdateType, string Id);
        Task<BaseResultDto<ProductDto>> DuplicateAsyncDto(ProductDuplicateDto productDuplicateDto);
        Task<BaseResultDto> ChangeProductVarietiesAsync(ProductDto product);
        /// <summary>کالاهای هم‌نوعِ دقیق (خاک گربه ↔ خاک گربه) با حیوان سازگار؛ بی‌ربط هرگز.</summary>
        Task<ProductSimilarVDto> SimilarAsync(long productId, int take);
        /// <summary>«در کنارش خریداری شده»: کالاهای مکمل و مرتبط (دست‌چینِ ادمین اول، بعد هوشمند)، فقط موجود.</summary>
        Task<ProductSimilarVDto> BoughtTogetherAsync(long productId, int take);
        /// <summary>«چیزی را فراموش نکردید؟»: پیشنهاد مکمل برای کل سبد (کاربر لاگین‌شده یا uniqueId مهمان).</summary>
        Task<CartSuggestionsVDto> CartSuggestionsAsync(long? userId, string uniqueId, long? storeId, int take);
    }
}
