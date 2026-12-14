using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Service;
using Application.Services.Order.ShippingSrv.Iface;
using Application.Services.ProductSrvs.ProductItemSrv.Dto;
using Application.Services.ProductSrvs.ProductItemSrv.Iface;
using Application.Services.ProductSrvs.ProductSrv.Dto;
using Application.Services.ProductSrvs.ProductSrv.Iface;
using Application.Services.ProductSrvs.ProductStockAlertSrv.Iface;
using Application.Services.ProductSrvs.StoreSrv;
using Application.Services.ProductSrvs.VarietyItemSrv.Dto;
using Application.Services.ProductSrvs.VarietySrv.Dto;
using AutoMapper;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;


namespace Application.Services.ProductSrvs.ProductItemSrv
{
    public class ProductItemService : CommonSrv<ProductItem, ProductItemDto>, IProductItemService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IProductService _productService;
        private readonly IProductStockAlertService _productStockAlertService;
        private readonly ILogger<ProductItemService> _logger;
        private readonly IStoreWorkingHourService _workingHourService;
        public ProductItemService(IDataBaseContext _context, IMapper mapper, IProductService productService, IProductStockAlertService productStockAlertService, ILogger<ProductItemService> logger, IStoreWorkingHourService workingHourService) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            this._productService = productService;
            this._productStockAlertService = productStockAlertService;
            this._logger = logger;
            _workingHourService = workingHourService;
        }

        public ProductItemSearchDto SearchDto(ProductItemInputDto dto)
        {

            var model = _context.ProductItems.AsNoTracking().Include(s => s.Store).Include(s => s.VarietyItem).Include(s => s.VarietyItem2)
                .Where(item => !item.Deleted);
            if (dto.ProductId.HasValue)
            {
                model = model.Where(s => s.ProductId.Equals(dto.ProductId));
            }
            if (dto.StoreId.HasValue)
            {
                model = model.Where(s => s.StoreId.Equals(dto.StoreId));
            }
            var prefix = ProductItemBarcode.Normalize(dto.Barcode);
            if (prefix != null)
                model = ProductItemBarcode.Matching(model, prefix);
            if (dto.Active.HasValue) model = model.Where(i => i.Active == dto.Active.Value);
            var term = dto.Q?.Trim();
            var barcode = ProductItemBarcode.Normalize(term);
            if (barcode != null)
            {
                model = model.Where(i => (i.Barcode != null && i.Barcode.StartsWith(barcode))
                    || i.Product.Name.Contains(term) || i.Product.SecondName.Contains(term)
                    || i.Product.CodeValue.Contains(term) || i.Product.Brand.Name.Contains(term));
            }
            var exactBarcode = prefix ?? barcode;
            var ordered = exactBarcode == null
                ? model.OrderByDescending(i => i.ProductId)
                : model.OrderByDescending(i => i.Barcode == exactBarcode).ThenByDescending(i => i.ProductId);
            model = ordered.ThenByDescending(i => i.Quantity).ThenBy(i => i.Id);
            var result = new ProductItemSearchDto(dto, model, mapper);
            if (dto.StoreId.HasValue)
            {
                var availability = ProductAvailabilityReader.Read(_context, dto.StoreId.Value, result.List.Select(i => i.ProductId));
                foreach (var row in result.List)
                    if (availability.TryGetValue(row.ProductId, out var value)) row.Availability = value;
            }
            return result;

        }
        public async Task<BaseResultDto> UpdateBarcodeAsync(long id, long storeId, string barcode)
        {
            var value = ProductItemBarcode.Normalize(barcode);
            if (id <= 0 || storeId <= 0 || value?.Length > ProductItem.BarcodeMaxLength)
                return new BaseResultDto(false, Resource.Notification.InvalidData);
            var updated = await _context.ProductItems.Where(i => i.Id == id && i.StoreId == storeId && !i.Deleted)
                .ExecuteUpdateAsync(set => set.SetProperty(i => i.Barcode, value));
            return updated == 1 ? new BaseResultDto(true) : new BaseResultDto(false, "آیتم فروشگاه پیدا نشد.");
        }

        public void InsertOrUpdate(ProductItemDto productItem)
        {
            var item = _context.ProductItems.AsTracking().FirstOrDefault(s => s.ProductId == productItem.ProductId && s.VarietyItemId == productItem.VarietyItemId && s.VarietyItem2Id == productItem.VarietyItem2Id && s.StoreId == productItem.StoreId && s.Deleted == false);
            if (item != null)
            {
                item.BasePrice = productItem.BasePrice;
                item.Price = productItem.BasePrice;
                item.Quantity = productItem.Quantity;
                item.Active = productItem.Active;
                item.Warranty = productItem.Warranty;
                // کلاینت‌هایی که فقط قیمت یا موجودی را می‌فرستند نباید بارکد ثبت‌شده را پاک کنند.
                if (productItem.Barcode != null) item.Barcode = ProductItemBarcode.Normalize(productItem.Barcode);
                item.ExpiryRange = productItem.ExpiryRange;
                item.ConditionStatus = productItem.ConditionStatus;
                item.ConditionDescription = productItem.ConditionStatus is 2 or 3 ? productItem.ConditionDescription?.Trim() : null;
            }
            else
            {
                if (productItem.BasePrice > 0 && productItem.Quantity >= 0)
                {
                    item = mapper.Map<ProductItem>(productItem);
                    item.Barcode = ProductItemBarcode.Normalize(productItem.Barcode);
                    item.SystemActive = true;
                    _context.ProductItems.Add(item);
                }
            }
            _context.SaveChanges();
        }
        public void InsertOrUpdate(List<ProductItemDto> productItemListUpdate)
        {
            foreach (var item in productItemListUpdate)
            {
                InsertOrUpdate(item);
            }
        }
        public async Task<BaseResultDto> InsertOrUpdateAsync(ProductItemListUpdateDto productItemListUpdate, bool veterinaryImport = false)
        {
            if (productItemListUpdate == null || productItemListUpdate.ProductId <= 0 || productItemListUpdate.StoreId <= 0 || productItemListUpdate.ProductItems == null || !productItemListUpdate.ProductItems.Any())
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            if (veterinaryImport)
            {
                if (!await VeterinaryImportPolicy.IsEnabledAsync(_context, productItemListUpdate.StoreId))
                    return new BaseResultDto(false, VeterinaryImportPolicy.DisabledMessage, VeterinaryImportPolicy.DisabledCode);

                foreach (var item in productItemListUpdate.ProductItems)
                    item.Barcode = ProductItemBarcode.NormalizeForCatalogImport(item.Barcode);
            }

            if (productItemListUpdate.ProductItems.Any(item => item.BasePrice < 0 || item.Quantity < 0))
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            if (productItemListUpdate.ProductItems.Any(item => ProductItemBarcode.Normalize(item.Barcode)?.Length > ProductItem.BarcodeMaxLength))
                return new BaseResultDto(false, "بارکد حداکثر ۶۴ نویسه است.");

            if (productItemListUpdate.ProductItems.Any(item =>
                (item.ExpiryRange.HasValue && (item.ExpiryRange < 1 || item.ExpiryRange > 3)) ||
                (item.ConditionStatus.HasValue && (item.ConditionStatus < 1 || item.ConditionStatus > 3)) ||
                (item.ConditionStatus is 2 or 3 && string.IsNullOrWhiteSpace(item.ConditionDescription)) ||
                item.ConditionDescription?.Length > 500))
                return new BaseResultDto(false, "بازه انقضا یا وضعیت سلامت نامعتبر است؛ برای کالای آسیب‌دیده توضیح بنویسید.");

            var productVarieties = await _context.Products.AsNoTracking()
                .Where(product => product.Id == productItemListUpdate.ProductId)
                .Select(product => new { product.VarietyId, product.Variety2Id })
                .FirstOrDefaultAsync();
            if (productVarieties == null)
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            var validValues1 = productVarieties.VarietyId.HasValue
                ? (await _context.VarietyItems.AsNoTracking()
                    .Where(value => value.VarietyId == productVarieties.VarietyId.Value && !value.Deleted)
                    .Select(value => value.Id).ToListAsync()).ToHashSet()
                : new HashSet<long>();
            var validValues2 = productVarieties.Variety2Id.HasValue
                ? (await _context.VarietyItems.AsNoTracking()
                    .Where(value => value.VarietyId == productVarieties.Variety2Id.Value && !value.Deleted)
                    .Select(value => value.Id).ToListAsync()).ToHashSet()
                : new HashSet<long>();
            if (!ProductVarietyRules.RowsAreValid(
                    productVarieties.VarietyId,
                    productVarieties.Variety2Id,
                    validValues1,
                    validValues2,
                    productItemListUpdate.ProductItems.Select(item => (item.VarietyItemId, item.VarietyItem2Id))))
                return new BaseResultDto(false, Resource.Notification.ProductItemVarietyInvalid);

            try
            {
                productItemListUpdate.ProductItems.ForEach(s => s.StoreId = productItemListUpdate.StoreId);
                productItemListUpdate.ProductItems.ForEach(s => s.ProductId = productItemListUpdate.ProductId);
                productItemListUpdate.ProductItems.ForEach(s =>
                    s.ConditionDescription = s.ConditionStatus is 2 or 3 ? s.ConditionDescription?.Trim() : null);

                var submittedKeys = productItemListUpdate.ProductItems
                    .Select(item => BuildInventoryKey(item.VarietyItemId, item.VarietyItem2Id))
                    .ToHashSet();
                var previousItems = await _context.ProductItems
                    .AsNoTracking()
                    .Where(item => item.ProductId == productItemListUpdate.ProductId && item.StoreId == productItemListUpdate.StoreId && !item.Deleted)
                    .ToListAsync();

                InsertOrUpdate(productItemListUpdate.ProductItems);

                try
                {
                    var currentItems = await _context.ProductItems
                        .AsNoTracking()
                        .Include(item => item.Store)
                        .Where(item => item.ProductId == productItemListUpdate.ProductId && item.StoreId == productItemListUpdate.StoreId && !item.Deleted)
                        .ToListAsync();
                    var previousByKey = previousItems
                        .GroupBy(item => BuildInventoryKey(item.VarietyItemId, item.VarietyItem2Id))
                        .ToDictionary(group => group.Key, group => group.First());
                    var restockedItems = currentItems
                        .Where(item => submittedKeys.Contains(BuildInventoryKey(item.VarietyItemId, item.VarietyItem2Id)) &&
                                       item.Quantity > 0 && item.Active && item.SystemActive && item.Store != null && item.Store.Active &&
                                       (!previousByKey.TryGetValue(BuildInventoryKey(item.VarietyItemId, item.VarietyItem2Id), out var previous) || previous.Quantity <= 0))
                        .GroupBy(item => new { item.ProductId, item.StoreId })
                        .Select(group => group.Key)
                        .ToList();

                    foreach (var restockedItem in restockedItems)
                        await _productStockAlertService.NotifyRestockedAsync(restockedItem.ProductId, restockedItem.StoreId);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Product items were saved for store {StoreId} and product {ProductId}, but restock notifications could not be sent.", productItemListUpdate.StoreId, productItemListUpdate.ProductId);
                }

                try
                {
                    await _productService.UpdateProductPriceAsync(ProductUpdateTypeEnum.Product, Id: productItemListUpdate.ProductId.ToString());
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Product items were saved for store {StoreId} and product {ProductId}, but the product-price recalculation failed.", productItemListUpdate.StoreId, productItemListUpdate.ProductId);
                }

                return new BaseResultDto(true);

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to save product items for store {StoreId} and product {ProductId}.", productItemListUpdate.StoreId, productItemListUpdate.ProductId);
                return new BaseResultDto(false, Resource.Notification.Unsuccess);
            }
        }

        private static string BuildInventoryKey(long? varietyItemId, long? varietyItem2Id)
            => $"{varietyItemId?.ToString() ?? "null"}|{varietyItem2Id?.ToString() ?? "null"}";
        public async Task<BaseResultDto> GetInsertOrUpdateListAsync(ProductItemListRequestDto productItemListrequest)
        {
            ProductItemListUpdateDto productItemListUpdate = new ProductItemListUpdateDto();
            productItemListUpdate.ProductId = productItemListrequest.ProductId;
            productItemListUpdate.StoreId = productItemListrequest.StoreId;
            var product = await _context.Products.AsTracking().Include(s => s.Variety).ThenInclude(s => s.VarietyItems.Where(s => s.Deleted == false)).Include(s => s.Variety2).ThenInclude(s => s.VarietyItems.Where(s => s.Deleted == false)).Include(s => s.ProductItems.Where(p => p.Deleted == false && p.StoreId == productItemListUpdate.StoreId)).ThenInclude(s => s.Store).FirstOrDefaultAsync(s => s.Id == productItemListUpdate.ProductId);
            productItemListUpdate.ProductItems = new List<ProductItemDto>();
            productItemListUpdate.Product = mapper.Map<ProductMinVDto>(product);
            var newItem = new ProductItemDto()
            {
                ProductId = productItemListUpdate.ProductId,
                Active = true,
                StoreId = productItemListUpdate.StoreId,
            };
            if (product.Variety == null && product.Variety2 == null)
            {
                var item = product.ProductItems.FirstOrDefault(s => s.VarietyItemId == null);
                if (item != null)
                    mapper.Map(item, newItem);
                productItemListUpdate.ProductItems.Add(newItem);
            }
            else
            {
                var varietyItems = new List<VarietyItem>();
                if (product.Variety != null)
                {
                    varietyItems = product.Variety.VarietyItems.ToList();
                    if (productItemListrequest.VarietyItemIds?.Count > 0)
                    {
                        var keep = product.ProductItems.Where(i => i.VarietyItemId.HasValue).Select(i => i.VarietyItemId.Value).ToHashSet();
                        keep.UnionWith(productItemListrequest.VarietyItemIds);
                        varietyItems = varietyItems.Where(v => keep.Contains(v.Id)).ToList();
                    }
                }
                else
                {
                    varietyItems.Add(null);
                }
                var varietyItems2 = new List<VarietyItem>();
                if (product.Variety2 != null)
                {
                    varietyItems2 = product.Variety2.VarietyItems.ToList();
                    if (productItemListrequest.Variety2ItemIds?.Count > 0)
                    {
                        var keep2 = product.ProductItems.Where(i => i.VarietyItem2Id.HasValue).Select(i => i.VarietyItem2Id.Value).ToHashSet();
                        keep2.UnionWith(productItemListrequest.Variety2ItemIds);
                        varietyItems2 = varietyItems2.Where(v => keep2.Contains(v.Id)).ToList();
                    }
                }
                else
                {
                    varietyItems2.Add(null);
                }
                foreach (var varietyItem in varietyItems)
                {
                    long? vi1 = null;
                    if (varietyItem != null)
                        vi1 = varietyItem.Id;
                    foreach (var varietyItem2 in varietyItems2)
                    {
                        long? vi2 = null;
                        if (varietyItem2 != null)
                            vi2 = varietyItem2.Id;
                        newItem = new ProductItemDto();
                        var item = product.ProductItems.FirstOrDefault(s => s.VarietyItemId == vi1 && s.VarietyItem2Id == vi2);
                        if (item != null)
                        {
                            mapper.Map(item, newItem);
                        }
                        else
                        {
                            newItem.VarietyItem = mapper.Map<VarietyItemVDto>(varietyItem);
                            newItem.VarietyItem2 = mapper.Map<VarietyItemVDto>(varietyItem2);
                            newItem.VarietyItemId = varietyItem?.Id;
                            newItem.VarietyItem2Id = varietyItem2?.Id;
                            newItem.StoreId = productItemListUpdate.StoreId;
                            newItem.Active = true;

                        }
                        productItemListUpdate.ProductItems.Add(newItem);
                    }
                }
            }
            var availability = ProductAvailabilityReader.Read(_context, productItemListUpdate.StoreId, new[] { productItemListUpdate.ProductId });
            productItemListUpdate.Availability = availability.GetValueOrDefault(productItemListUpdate.ProductId);
            return new BaseResultDto<ProductItemListUpdateDto>(true, productItemListUpdate);
        }


        public async Task<BaseResultDto<ProductItemVDto>> IsSalable(long productItemId, int count)
        {
            var item = await _context.ProductItems.FirstOrDefaultAsync(x => x.Id == productItemId);
            if (item != null)
            {
                if (item.SystemActive)
                {
                    if (item.Quantity >= count)
                    {
                        return new BaseResultDto<ProductItemVDto>(true, data: mapper.Map<ProductItemVDto>(item));
                    }
                    else
                    {
                        return new BaseResultDto<ProductItemVDto>(false, val: Resource.Notification.InsufficientInventory, null);
                    }
                }
            }
            return new BaseResultDto<ProductItemVDto>(false, val: Resource.Notification.TheProductUnavailable, null);

        }

        public async Task<BaseResultDto> GetProductVarietyStructureAsync(long productId)
        {
            var product = await _context.Products.AsNoTracking()
                .Where(p => p.Id == productId)
                .Select(p => new { p.Id, p.VarietyId, p.Variety2Id })
                .FirstOrDefaultAsync();
            if (product == null)
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            async Task<ProductVarietyDto> LoadAsync(long? varietyId)
            {
                if (!varietyId.HasValue)
                    return null;
                var variety = await _context.Varieties.AsNoTracking()
                    .Where(v => v.Id == varietyId.Value && !v.Deleted)
                    .Select(v => new { v.UpdateDate, v.Id, v.Name, v.Label })
                    .FirstOrDefaultAsync();
                if (variety == null)
                    return null;
                var values = await _context.VarietyItems.AsNoTracking()
                    .Where(v => v.VarietyId == variety.Id && !v.Deleted)
                    .OrderBy(v => v.Id)
                    .Select(v => new ProductVarietyValueDto { UpdateDate = v.UpdateDate, Id = v.Id, Name = v.Name, Label = v.Label })
                    .ToListAsync();
                return new ProductVarietyDto { UpdateDate = variety.UpdateDate, Id = variety.Id, Name = variety.Name, Label = variety.Label, Values = values };
            }

            return new BaseResultDto<ProductVarietyStructureDto>(true, new ProductVarietyStructureDto
            {
                ProductId = product.Id,
                Variety = await LoadAsync(product.VarietyId),
                Variety2 = await LoadAsync(product.Variety2Id)
            });
        }

        public async Task<BaseResultDto> GetVarietyAsync(long productId)
        {
            var product = await _context.Products.AsTracking().Include(s => s.Variety).Include(s => s.Variety2) .Include(s => s.ProductItems.OrderByDescending(o => o.SystemActive).ThenBy(s => s.Price)).ThenInclude(s => s.Store).FirstOrDefaultAsync(s => s.Id == productId && s.Status.Label == ProductStatusEnum.ProductStatus_Available.ToString() && s.Active && s.Deleted == false);
            if (product != null && product.ProductItems.Any())
            {
                var result = new ProductItemVarietyVDto();
                result.Variety = mapper.Map<VarietyShowVDto>(product.Variety);
                var group = product.ProductItems.GroupBy(g => g.VarietyItem);
                foreach (var item in group)
                {

                    result.VarietyItems.Add(mapper.Map<VarietyItemShowVDto>(item));
                }
                return new BaseResultDto<ProductItemVarietyVDto>(true, result);
            }
            return new BaseResultDto(false);

        }
        public async Task<BaseResultDto> GetVariety2Async(long productId, long? varietyItem1Id, long? varietyItem2Id, long? storeId = null)
        {
            var product = await _context.Products.Include(s => s.Variety).Include(s => s.Variety2).FirstOrDefaultAsync(s => s.Id == productId && s.Status.Label == ProductStatusEnum.ProductStatus_Available.ToString() && s.Active && s.Deleted == false);
            if (product != null)
            {
                var result = new ProductItemVariety2VDto();
                result.Variety1 = mapper.Map<VarietyShowVDto>(product.Variety);
                result.Variety2 = mapper.Map<VarietyShowVDto>(product.Variety2);
                result.VarietyItem1Id = varietyItem1Id;
                result.VarietyItem2Id = varietyItem2Id;
                var hasVariety1 = product.VarietyId != null;
                var hasVariety2 = product.Variety2Id != null;
                var productItems = _context.ProductItems
                    .Include(s => s.VarietyItem)
                    .Include(s => s.VarietyItem2)
                    .Include(s => s.Store)
                    .Include(s => s.DiscountGroup)
                    .Where(s => !s.Deleted && s.ProductId == productId && s.SystemActive
                                && (!hasVariety1 || s.VarietyItemId != null)
                                && (!hasVariety2 || s.VarietyItem2Id != null))
                    .OrderByDescending(o => o.SystemActive)
                    .ThenBy(o => o.Price);
                if (await productItems.AnyAsync())
                {
                    if (result.Variety1 != null)
                    {
                        var group = productItems.GroupBy(g => g.VarietyItem);
                        result.VarietyItems1 = mapper.Map<List<VarietyItemMinVDto>>(group.Select(s => s.Key).ToList());
                        if (result.VarietyItem1Id == null || !result.VarietyItems1.Any(v => v.Id == result.VarietyItem1Id))
                            result.VarietyItem1Id = result.VarietyItems1.FirstOrDefault()?.Id;
                        if (result.Variety2 != null)
                        {
                            if (result.VarietyItem2Id == null)
                            {
                                result.VarietyItems2 = mapper.Map<List<VarietyItemMinVDto>>(group.ToList().First().ToList().Select(s => s.VarietyItem2).ToList());
                                result.VarietyItem2Id = result.VarietyItems2.FirstOrDefault()?.Id;
                            }
                            else
                                result.VarietyItems2 = mapper.Map<List<VarietyItemMinVDto>>(
                                    (group.ToList().FirstOrDefault(g => g.Key.Id == result.VarietyItem1Id)?.ToList() ?? new List<ProductItem>())
                                        .Select(s => s.VarietyItem2).DistinctBy(d => d.Id).ToList());
                        }
                    }
                    var selected = await productItems.Where(s => s.VarietyItemId == result.VarietyItem1Id && s.VarietyItem2Id == result.VarietyItem2Id).ToListAsync();
                    var expressItemIds = await GetExpressProductItemIdsAsync(selected);
                    result.ProductItems = mapper.Map<List<ProductItemShowVDto>>(selected);
                    foreach (var item in result.ProductItems.Where(item => item.Store != null))
                        item.Store.ExpressShippingEnabled = expressItemIds.Contains(item.Id);
                    result.Offers = BuildOffers(selected, storeId, expressItemIds);
                    result.PreferredStoreId = result.Offers.FirstOrDefault(o => o.IsPreferred)?.StoreId;
                    return new BaseResultDto<ProductItemVariety2VDto>(true, result);
                }
            }

            return new BaseResultDto(false);

        }

        public async Task<BaseResultDto<ProductItemForProductDto>> GetForProductVDto(long productId, long? storeId = null)
        {
            var product = await _context.Products.IgnoreAutoIncludes().Include(s => s.Variety).Include(s => s.Variety2).FirstOrDefaultAsync(s => s.Id == productId);
            if (product == null)
                return new BaseResultDto<ProductItemForProductDto>(false, Resource.Notification.NothingFound, null);

            var items = await _context.ProductItems.AsNoTracking()
                .Include(s => s.Store).ThenInclude(s => s.Type)
                .Include(s => s.Store).ThenInclude(s => s.Picture)
                .Include(s => s.VarietyItem).Include(s => s.VarietyItem2)
                .Where(s => s.ProductId == productId && s.Active && s.SystemActive && !s.Deleted && s.Store.Active && !s.Store.Deleted)
                .OrderBy(s => s.Price).ThenBy(s => s.Id)
                .ToListAsync();

            var result = mapper.Map<ProductItemForProductDto>(product);
            var expressItemIds = await GetExpressProductItemIdsAsync(items);
            result.ProductItems = mapper.Map<List<ProductItemForProductVDto>>(items);
            foreach (var item in result.ProductItems.Where(item => item.Store != null))
                item.Store.ExpressShippingEnabled = expressItemIds.Contains(item.Id);
            result.Offers = BuildOffers(items, storeId, expressItemIds);
            result.PreferredStoreId = result.Offers.FirstOrDefault(o => o.IsPreferred)?.StoreId;
            return new BaseResultDto<ProductItemForProductDto>(true, result);
        }

        private async Task<HashSet<long>> GetExpressProductItemIdsAsync(List<ProductItem> items)
        {
            var candidates = items.Where(item => item.Active && item.Quantity > 0 && item.Price > 0 && item.Store?.ExpressShippingEnabled == true).ToList();
            if (candidates.Count == 0)
                return new HashSet<long>();

            var storeIds = candidates.Select(item => item.StoreId).Distinct().ToList();
            var expressStoreIds = (await _workingHourService.ExpressAvailableStoreIds(DateTime.UtcNow)
                .Where(storeId => storeIds.Contains(storeId)).ToListAsync()).ToHashSet();
            return candidates.Where(item => expressStoreIds.Contains(item.StoreId)).Select(item => item.Id).ToHashSet();
        }

        /// <summary>هر فروشگاه ارزان‌ترین آیتمِ موجودش؛ فروشگاه‌ها از کم‌قیمت به پرقیمت (قیمت مساوی ⇒ شناسه‌ی فروشگاه).</summary>
        private List<ProductStoreOfferVDto> BuildOffers(IEnumerable<ProductItem> items, long? preferredStoreId, HashSet<long> expressItemIds)
        {
            return items
                .Where(i => i.Price > 0 && i.Quantity > 0)
                .GroupBy(i => i.StoreId)
                .Select(g => g.OrderBy(i => i.Price).ThenBy(i => i.Id).First())
                .OrderBy(i => i.Price).ThenBy(i => i.StoreId)
                .Select(i =>
                {
                    var store = mapper.Map<Application.Services.ProductSrvs.StoreSrv.Dto.StoreMinVDto>(i.Store);
                    if (store != null)
                        store.ExpressShippingEnabled = expressItemIds.Contains(i.Id);
                    return new ProductStoreOfferVDto
                    {
                        UpdateDate = i.UpdateDate,
                        StoreId = i.StoreId,
                        Store = store,
                        ProductItemId = i.Id,
                        Price = i.Price,
                        BasePrice = i.BasePrice,
                        DiscountPercent = i.DiscountPercent,
                        Quantity = i.Quantity,
                        ExpiryRange = i.ExpiryRange,
                        ConditionStatus = i.ConditionStatus,
                        ConditionDescription = i.ConditionDescription,
                        IsPreferred = preferredStoreId.HasValue && i.StoreId == preferredStoreId.Value,
                    };
                })
                .ToList();
        }
    }
}
