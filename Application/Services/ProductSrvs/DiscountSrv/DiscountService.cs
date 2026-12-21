using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Helpers;
using Application.Services.ProductSrvs.DiscountSrv.Dto;
using Application.Services.ProductSrvs.DiscountSrv.IFace;
using Application.Services.ProductSrvs.ProductSrv.Iface;
using Application.Services.Setting.CodeSrv.Iface;
using Application.Services.StoreSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ProductSrvs.DiscountSrv
{
    public class DiscountService : IDiscountService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly ICodeService _codeService;
        private readonly IProductService _productService;
        private readonly IStoreService _storeService;
        public DiscountService(IDataBaseContext _context, IMapper mapper, IStoreService storeService, ICodeService codeService, IProductService productService)
        {
            this._context = _context;
            this.mapper = mapper;
            this._codeService = codeService;
            this._productService = productService;
            this._storeService = storeService;
        }

        public async Task SyncExpiredAsync()
        {
            var now = DiscountCalendar.Now;
            var expired = _context.Discounts.Where(s => s.Active && !s.Deleted && s.EndDate <= now);
            var stalePrices = _context.ProductItems.Where(item => item.Active && !item.Deleted && item.DiscountEndDate <= now);
            var storeIds = await expired.Select(s => s.StoreId).Union(stalePrices.Select(item => item.StoreId))
                .ToListAsync();
            var errors = new List<Exception>();
            foreach (var storeId in storeIds)
            {
                try
                {
                    await using var transaction = await _context.BeginTransactionAsync();
                    await _context.AcquireTransactionLockAsync($"store-discounts:{storeId}");
                    await expired.Where(s => s.StoreId == storeId)
                        .ExecuteUpdateAsync(update => update.SetProperty(s => s.Active, false));
                    await RefreshStoreDiscountsAsync(storeId);
                    await transaction.CommitAsync();
                }
                catch (Exception ex)
                {
                    errors.Add(new InvalidOperationException($"Could not expire discounts for store {storeId}.", ex));
                }
            }
            if (errors.Count > 0)
                throw new AggregateException(errors);
        }

        public async Task<BaseResultDto> ActiveAsync(DiscountDto discount, bool byAdmin = false)
        {
            await using var transaction = await _context.BeginTransactionAsync();
            await _context.AcquireTransactionLockAsync($"store-discounts:{discount.StoreId}");
            var item = await _context.Discounts.AsTracking()
                .FirstOrDefaultAsync(s => s.Id == discount.Id && s.StoreId == discount.StoreId && !s.Deleted);
            if (item != null)
            {
                if (item.FundedByPastil && !byAdmin)
                    return new BaseResultDto(false, Resource.Notification.DiscountPastilOnlyAdmin);
                if (discount.Active && item.EndDate <= DiscountCalendar.Now)
                    return new BaseResultDto(false, Resource.Notification.TheDateNotCorrect);
                if (item.FundedByPastil && discount.Active)
                {
                    var error = await CheckPastilPercentAsync(item.StoreId, item.Percent);
                    if (error != null)
                        return new BaseResultDto(false, error);
                }
                item.Active = discount.Active;
                await _context.SaveChangesAsync();
                await RefreshStoreDiscountsAsync(item.StoreId);
                await transaction.CommitAsync();

                return new BaseResultDto(true);
            }
            return new BaseResultDto(false);
        }

        public async Task<BaseResultDto> DeleteAsync(DiscountDto discount, bool byAdmin = false)
        {
            await using var transaction = await _context.BeginTransactionAsync();
            await _context.AcquireTransactionLockAsync($"store-discounts:{discount.StoreId}");
            var item = await _context.Discounts.AsTracking()
                .FirstOrDefaultAsync(s => s.Id == discount.Id && s.StoreId == discount.StoreId && !s.Deleted);
            if (item != null)
            {
                if (item.FundedByPastil && !byAdmin)
                    return new BaseResultDto(false, Resource.Notification.DiscountPastilOnlyAdmin);
                item.Deleted = true;
                await _context.SaveChangesAsync();

                await RefreshStoreDiscountsAsync(item.StoreId);
                await transaction.CommitAsync();

                return new BaseResultDto(true);
            }
            return new BaseResultDto(false);
        }

        public async Task<BaseResultDto> FindAsyncDto(long id)
        {
            var Discount = await _context.Discounts.Include(s => s.Type).Include(s => s.Store).Include(s => s.Category).Include(s => s.Brand).Include(s => s.Product).Include(s => s.Product).FirstOrDefaultAsync(s => s.Id.Equals(id));
            if (Discount != null)
            {
                return new BaseResultDto<DiscountDto>(true, mapper.Map<DiscountDto>(Discount));
            }
            return new BaseResultDto(false, val: Resource.Notification.ResourceNotFind);
        }


        public async Task<BaseResultDto> InsertAsync(DiscountDto discount, bool byAdmin = false)
        {
            var updatingPrices = false;
            try
            {
                if (!byAdmin)
                    discount.FundedByPastil = false;
                if (discount.EndDate != null)
                    discount.EndDate = discount.EndDate.Value.Date;
                if (discount.Percent < 1 || discount.Percent > 99)
                {
                    return new BaseResultDto(false, val1: Resource.Notification.ThePercentageRangeNotCorrect, val2: nameof(discount.Percent));
                }
                if (discount.EndDate <= DiscountCalendar.Now)
                {
                    return new BaseResultDto(false, val1: Resource.Notification.TheDateNotCorrect, val2: nameof(discount.EndDate));
                }
                if (!await _context.Stores.AnyAsync(store => store.Id == discount.StoreId && !store.Deleted))
                    return new BaseResultDto(false, "فروشگاه این حساب برای ثبت تخفیف پیدا نشد.", nameof(discount.StoreId));
                if (!await _context.DiscountGroups.AnyAsync(group => group.Id == discount.DiscountGroupId && (byAdmin || group.Active)))
                    return new BaseResultDto(false, "گروه تخفیف انتخاب‌شده در دسترس نیست.", nameof(discount.DiscountGroupId));

                var type = await _codeService.GetByIdAsync(discount.TypeId);
                if (type == null || !Enum.TryParse<DiscountTypeEnum>(type.Label, out var scope) || scope.ToString() != type.Label)
                    return new BaseResultDto(false, "نوع تخفیف انتخاب‌شده معتبر نیست.", nameof(discount.TypeId));

                var missingTarget = scope switch
                {
                    DiscountTypeEnum.DiscountType_Category when discount.CategoryId is not > 0 => Resource.Field.Category,
                    DiscountTypeEnum.DiscountType_Brand when discount.BrandId is not > 0 => Resource.Field.Brand,
                    DiscountTypeEnum.DiscountType_Product when discount.ProductId is not > 0 => Resource.Field.Product,
                    DiscountTypeEnum.DiscountType_ProductItem when discount.ProductItemId is not > 0 => Resource.Field.ProductItem,
                    _ => null
                };
                if (missingTarget != null)
                    return new BaseResultDto<DiscountDto>(false, string.Format(Resource.Pattern.PleaseSelectT1, missingTarget), discount);

                discount.CategoryId = scope == DiscountTypeEnum.DiscountType_Category ? discount.CategoryId : null;
                discount.BrandId = scope == DiscountTypeEnum.DiscountType_Brand ? discount.BrandId : null;
                discount.ProductId = scope == DiscountTypeEnum.DiscountType_Product ? discount.ProductId : null;
                discount.ProductItemId = scope == DiscountTypeEnum.DiscountType_ProductItem ? discount.ProductItemId : null;

                await using var transaction = await _context.BeginTransactionAsync();
                await _context.AcquireTransactionLockAsync($"store-discounts:{discount.StoreId}");
                List<long> itemIds = null;
                if (scope != DiscountTypeEnum.DiscountType_Store)
                {
                    itemIds = await TargetItems(discount).Select(item => item.Id).ToListAsync();
                    if (itemIds.Count == 0)
                        return new BaseResultDto<DiscountDto>(false, "DISCOUNT_TARGET_NOT_OWNED_BY_STORE", discount);
                }

                if (discount.FundedByPastil)
                {
                    var pastilError = await CheckPastilPercentAsync(discount.StoreId, discount.Percent);
                    if (pastilError != null)
                        return new BaseResultDto<DiscountDto>(false, pastilError, discount);
                }

                var item = mapper.Map<Discount>(discount);
                item.Id = 0;
                await _context.Discounts.AddAsync(item);
                await _context.SaveChangesAsync();
                if (item.Active)
                {
                    updatingPrices = true;
                    await RefreshStoreDiscountsAsync(discount.StoreId, itemIds);
                }
                await transaction.CommitAsync();

                return new BaseResultDto<DiscountDto>(true, mapper.Map<DiscountDto>(item));
            }
            catch (Exception ex)
            {
                new InvalidOperationException($"Could not create discount for store {discount.StoreId} (type {discount.TypeId}, group {discount.DiscountGroupId}).", ex)
                    .ToClientMessage();
                var message = updatingPrices
                    ? "به‌روزرسانی قیمت کالاهای فروشگاه انجام نشد. دوباره تلاش کنید."
                    : "ذخیرهٔ تخفیف فروشگاه انجام نشد. دوباره تلاش کنید.";
                return new BaseResultDto<DiscountDto>(false, message, discount);
            }
        }

        public DiscountSearchDto Search(DiscountInputDto searchDto)
        {
            var query = _context.Discounts.Include(s => s.Product).ThenInclude(s => s.Category).Include(s => s.ProductItem).ThenInclude(s => s.Product).ThenInclude(s => s.Category).Include(s => s.DiscountGroup).Include(s => s.Category).Include(s => s.Brand).Include(s => s.Type).Where(s => !s.Deleted).AsQueryable();
            if (searchDto.Available == true)
            {
                var now = DiscountCalendar.Now;
                query = query.Where(s => s.Active && (s.EndDate == null || s.EndDate > now));
            }
            if (searchDto.StoreId.HasValue)
            {
                query = query.Where(s => s.StoreId == searchDto.StoreId);
            }
            if (searchDto.CategoryId.HasValue)
            {
                query = query.Where(s => s.CategoryId == searchDto.CategoryId);
            }
            if (searchDto.BrandId.HasValue)
            {
                query = query.Where(s => s.BrandId == searchDto.BrandId);
            }
            if (searchDto.ProductId.HasValue)
            {
                var product = _context.Products.Include(s => s.Category).Include(s => s.Categories).Include(s => s.ProductItems.Where(s => searchDto.StoreId.HasValue ? s.StoreId == searchDto.StoreId : true)).AsTracking().FirstOrDefault(s => s.Id == searchDto.ProductId);
                if (product != null)
                {
                    var categoryIds = product.Categories.Select(s => s.Id).ToList();
                    var itemIds = product.ProductItems.Select(s => s.Id).ToList();
                    query = query.Where(s => s.ProductId == searchDto.ProductId || (s.CategoryId.HasValue && categoryIds.Any(a => a.Equals(s.CategoryId))) || (s.BrandId.HasValue && s.BrandId == product.BrandId) || (searchDto.StoreId.HasValue && s.StoreId == searchDto.StoreId.Value) || (s.ProductItemId.HasValue && itemIds.Any(a => a.Equals(s.ProductItemId.Value))));

                }
                else
                {
                    query = query.Where(s => s.ProductId == searchDto.ProductId);

                }

            }
            if (searchDto.ProductItemId.HasValue)
            {
                var productItem = _context.ProductItems.Include(s => s.Product).ThenInclude(s => s.Category).Include(s => s.Product).ThenInclude(s => s.Categories).FirstOrDefault(s => s.Id == searchDto.ProductItemId);
                if (productItem != null)
                {
                    var categoryIds = productItem.Product.Categories.Select(s => s.Id).ToList();

                    query = query.Where(s => s.ProductItemId == searchDto.ProductItemId || s.ProductId == productItem.ProductId || (s.CategoryId.HasValue && categoryIds.Any(a => a == s.CategoryId)) || (s.BrandId.HasValue && s.BrandId == productItem.Product.BrandId) || (searchDto.StoreId.HasValue ? s.StoreId == searchDto.StoreId : true));

                }
                else
                {
                    query = query.Where(s => s.ProductItemId == searchDto.ProductItemId);

                }
            }
            if (searchDto.DiscountType.HasValue)
            {
                query = query.Where(s => s.Type.Label == searchDto.DiscountType.ToString());
            }
            if (searchDto.SortBy != Common.Enumerable.SortEnum.Default)
            {
                switch (searchDto.SortBy)
                {
                    case Common.Enumerable.SortEnum.Default:
                        {
                            query = query.OrderByDescending(s => s.Id);

                            break;
                        }
                    case Common.Enumerable.SortEnum.New:
                        {
                            query = query.OrderByDescending(s => s.Id);
                            break;
                        }
                    case Common.Enumerable.SortEnum.Old:
                        {
                            query = query.OrderBy(s => s.Id);
                            break;
                        }
                    case Common.Enumerable.SortEnum.Inexpensive:
                        {
                            query = query.OrderBy(s => s.Percent);
                            break;
                        }
                    case Common.Enumerable.SortEnum.Expensive:
                        {
                            query = query.OrderByDescending(s => s.Percent);
                            break;
                        }

                    default:
                        break;
                }
            }
            return new DiscountSearchDto(searchDto, query, mapper);
        }

        /// <summary>تخفیفِ سهم پاستیل باید ≤ درصد کمیسیون (سهم پاستیل از فروش) همان فروشگاه باشد؛ null = معتبر.</summary>
        private async Task<string> CheckPastilPercentAsync(long storeId, int percent)
        {
            var commission = await _context.Stores.AsNoTracking().Where(s => s.Id == storeId && !s.Deleted).Select(s => (decimal?)s.CommissionPercent).FirstOrDefaultAsync();
            if (commission == null || percent > commission.Value)
                return string.Format(System.Globalization.CultureInfo.InvariantCulture, Resource.Notification.DiscountPastilPercentTooHigh, percent, (commission ?? 0m).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            return null;
        }

        private async Task RefreshStoreDiscountsAsync(long storeId, IReadOnlyCollection<long> itemIds = null)
        {
            if (itemIds == null)
                await _productService.UpdateProductPriceAsync(ProductUpdateTypeEnum.Store, storeId.ToString());
            else
                await _productService.UpdateProductPriceAsync(ProductUpdateTypeEnum.ProductItem, string.Join(",", itemIds));
            var now = DiscountCalendar.Now;
            var maxDiscount = await _context.Discounts.AsNoTracking()
                .Where(s => s.StoreId == storeId && s.Active && !s.Deleted &&
                    (s.EndDate == null || s.EndDate > now))
                .Select(s => (int?)s.Percent)
                .MaxAsync() ?? 0;
            await _storeService.SetMaxDiscountAsync(storeId, maxDiscount);
        }

        private IQueryable<ProductItem> TargetItems(DiscountDto discount)
        {
            var storeItems = _context.ProductItems.AsNoTracking()
                .Where(item => item.StoreId == discount.StoreId && !item.Deleted);
            if (discount.CategoryId.HasValue)
            {
                return storeItems.Where(item => item.Product.CategoryId == discount.CategoryId ||
                    item.Product.Categories.Any(category => category.Id == discount.CategoryId));
            }
            if (discount.BrandId.HasValue)
                return storeItems.Where(item => item.Product.BrandId == discount.BrandId);
            if (discount.ProductId.HasValue)
                return storeItems.Where(item => item.ProductId == discount.ProductId);
            return storeItems.Where(item => item.Id == discount.ProductItemId);
        }
    }
}
