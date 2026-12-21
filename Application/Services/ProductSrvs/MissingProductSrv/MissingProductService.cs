using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.CommonSrv.SearchSrv.Dto;
using Application.Services.ProductSrvs.AiProductMatchSrv.Iface;
using Application.Services.ProductSrvs.MissingProductSrv.Dto;
using Application.Services.ProductSrvs.MissingProductSrv.Iface;
using Application.Services.ProductSrvs.ProductItemSrv;
using Application.Services.ProductSrvs.ProductItemSrv.Dto;
using Application.Services.ProductSrvs.ProductItemSrv.Iface;
using Application.Services.ProductSrvs.ProductSrv.Dto;
using Application.Services.ProductSrvs.ProductSrv.Iface;
using Application.Services.ProductSrvs.StoreSrv;
using Entities.Entities;
using Entities.Entities.CommonField;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ProductSrvs.MissingProductSrv
{
    public class MissingProductService : IMissingProductService
    {
        private const int MaxBatchItems = 100;
        private const int MaxNameLength = 200;
        private const int MaxShortTextLength = 100;
        private const int MaxDescriptionLength = 2000;
        private const int MaxReasonLength = 500;
        private const long MaxImageBytes = 8 * 1024 * 1024;
        private const int SimilarProductCount = 5;
        private const int MaxPicturesPerRequest = 5;

        private const string MsgNotFound = "درخواست یافت نشد.";
        private const string MsgInvalid = "اطلاعات ارسال‌شده معتبر نیست.";
        private const string MsgNotEditable = "فقط پیش‌نویس یا درخواست ردشده قابل ویرایش است.";
        private const string MsgDuplicateName = "این نام قبلاً برای فروشگاه شما ثبت شده است.";
        private const string MsgPictureRequired = "برای ارسال، تصویر محصول لازم است.";
        private const string MsgNameRequired = "نام محصول لازم است.";
        private const string MsgAlreadySubmitted = "این درخواست قبلاً ارسال شده است.";
        private const string MsgNotSubmitted = "فقط درخواست ارسال‌شده قابل بررسی است.";
        private const string MsgPictureRejected = "تصویر معتبر نیست؛ فقط jpg، png یا webp تا ۸ مگابایت.";
        private const string MsgPictureUploadFailed = "آپلود تصویر ناموفق بود؛ دوباره تلاش کنید.";
        private const string MsgTooManyPictures = "حداکثر ۵ تصویر برای هر محصول مجاز است؛ یکی را حذف کنید.";
        private const string MsgPictureNotFound = "این تصویر برای درخواست پیدا نشد.";

        private readonly IDataBaseContext _context;
        private readonly IProductService _productService;
        private readonly IProductItemService _productItemService;
        private readonly IAiProductMatchFileClient _fileClient;
        private readonly IPushNotificationService _pushService;
        private readonly ILogger<MissingProductService> _logger;

        public MissingProductService(
            IDataBaseContext context,
            IProductService productService,
            IProductItemService productItemService,
            IAiProductMatchFileClient fileClient,
            IPushNotificationService pushService,
            ILogger<MissingProductService> logger)
        {
            _context = context;
            _productService = productService;
            _productItemService = productItemService;
            _fileClient = fileClient;
            _pushService = pushService;
            _logger = logger;
        }


        public async Task<BaseResultDto<MissingProductBatchResultDto>> CreateBatchAsync(long storeId, MissingProductBatchInputDto dto)
        {
            if (storeId <= 0 || dto?.Items == null || dto.Items.Count == 0 || dto.Items.Count > MaxBatchItems)
                return Fail<MissingProductBatchResultDto>(MsgInvalid);

            if (dto.Items.Any(item => VeterinaryImportPolicy.IsVeterinarySource(Trim(item?.Source, 30))) &&
                !await VeterinaryImportPolicy.IsEnabledAsync(_context, storeId))
                return Fail<MissingProductBatchResultDto>(VeterinaryImportPolicy.DisabledMessage, VeterinaryImportPolicy.DisabledCode);

            var now = DateTime.UtcNow;
            var candidates = new Dictionary<string, MissingProduct>();
            var alreadyKnown = 0;

            foreach (var item in dto.Items)
            {
                var name = item?.Name?.Trim();
                if (string.IsNullOrWhiteSpace(name) || name.Length > MaxNameLength)
                    continue;

                var key = SearchNormalizeHelper.NormalizeNoSpace(name);
                if (string.IsNullOrEmpty(key))
                    continue;

                if (candidates.ContainsKey(key))
                {
                    alreadyKnown++;
                    continue;
                }

                var barcode = ProductItemBarcode.NormalizeForCatalogImport(item.Barcode);
                if (barcode?.Length > ProductItem.BarcodeMaxLength || item.Price is < 0 || item.Quantity is < 0)
                    return Fail<MissingProductBatchResultDto>(MsgInvalid);

                var source = Trim(item.Source, 30) ?? "shelf";
                var autoSubmit = VeterinaryImportPolicy.IsVeterinarySource(source);
                candidates[key] = new MissingProduct
                {
                    StoreId = storeId,
                    Name = name,
                    NormalizedName = key,
                    Brand = Trim(item.Brand, MaxShortTextLength),
                    PackageSize = Trim(item.PackageSize, MaxShortTextLength),
                    Barcode = barcode,
                    Price = item.Price,
                    Quantity = item.Quantity,
                    Source = autoSubmit ? VeterinaryImportPolicy.Source : source,
                    Status = autoSubmit ? MissingProductStatus.Submitted : MissingProductStatus.Draft,
                    SubmittedDate = autoSubmit ? now : null,
                    CreateDate = now,
                    UpdateDate = now
                };
            }

            if (candidates.Count == 0)
                return new BaseResultDto<MissingProductBatchResultDto>(true, new MissingProductBatchResultDto { Created = 0, AlreadyKnown = alreadyKnown });

            var keys = candidates.Keys.ToList();
            var existingKeys = (await _context.MissingProducts
                .Where(x => x.StoreId == storeId && keys.Contains(x.NormalizedName))
                .Select(x => x.NormalizedName)
                .ToListAsync()).ToHashSet();

            var toInsert = candidates.Where(x => !existingKeys.Contains(x.Key)).Select(x => x.Value).ToList();
            alreadyKnown += candidates.Count - toInsert.Count;

            var created = 0;
            if (toInsert.Count > 0)
            {
                try
                {
                    await _context.MissingProducts.AddRangeAsync(toInsert);
                    await _context.SaveChangesAsync();
                    created = toInsert.Count;
                }
                catch (DbUpdateException ex) when (IsDuplicateKey(ex))
                {
                    foreach (var entity in toInsert)
                        _context.Entry(entity).State = EntityState.Detached;

                    foreach (var entity in toInsert)
                    {
                        try
                        {
                            entity.Id = 0;
                            await _context.MissingProducts.AddAsync(entity);
                            await _context.SaveChangesAsync();
                            created++;
                        }
                        catch (DbUpdateException inner) when (IsDuplicateKey(inner))
                        {
                            _context.Entry(entity).State = EntityState.Detached;
                            await SubmitExistingVeterinaryDraftAsync(entity);
                            alreadyKnown++;
                        }
                    }
                }
            }

            foreach (var candidate in candidates.Values.Where(x => existingKeys.Contains(x.NormalizedName)))
                await SubmitExistingVeterinaryDraftAsync(candidate);

            return new BaseResultDto<MissingProductBatchResultDto>(true, new MissingProductBatchResultDto { Created = created, AlreadyKnown = alreadyKnown });
        }

        private async Task SubmitExistingVeterinaryDraftAsync(MissingProduct request)
        {
            if (request.Status != MissingProductStatus.Submitted)
                return;

            await _context.MissingProducts
                .Where(x => x.StoreId == request.StoreId && x.NormalizedName == request.NormalizedName
                    && x.Status == MissingProductStatus.Draft && x.Source != null && x.Source.Trim().ToLower() == VeterinaryImportPolicy.Source)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(x => x.Status, MissingProductStatus.Submitted)
                    .SetProperty(x => x.SubmittedDate, request.SubmittedDate)
                    .SetProperty(x => x.UpdateDate, request.UpdateDate)
                    .SetProperty(x => x.Barcode, x => request.Barcode ??
                        (x.Barcode != null && x.Barcode.StartsWith(ProductItemBarcode.ClinicCodePrefix) ? null : x.Barcode))
                    .SetProperty(x => x.Price, x => request.Price ?? x.Price)
                    .SetProperty(x => x.Quantity, x => request.Quantity ?? x.Quantity));
        }

        public async Task<BaseResultDto<MissingProductListDto>> ListAsync(long storeId, int pageSize)
        {
            pageSize = Math.Clamp(pageSize <= 0 ? 200 : pageSize, 1, 200);

            var query = _context.MissingProducts.Where(x => x.StoreId == storeId);
            var total = await query.CountAsync();
            var items = await query
                .Include(x => x.Picture)
                .OrderByDescending(x => x.Id)
                .Take(pageSize)
                .ToListAsync();

            return new BaseResultDto<MissingProductListDto>(true, new MissingProductListDto
            {
                Items = items.Select(ToDto).ToList(),
                Total = total
            });
        }

        public async Task<BaseResultDto<MissingProductDto>> UpdateAsync(long storeId, MissingProductUpdateDto dto)
        {
            var entity = await FindOwnAsync(storeId, dto?.Id ?? 0, includePicture: true);
            if (entity == null)
                return Fail<MissingProductDto>(MsgNotFound, 3);

            if (entity.Status != MissingProductStatus.Draft && entity.Status != MissingProductStatus.Rejected)
                return Fail<MissingProductDto>(MsgNotEditable);

            var name = dto.Name?.Trim();
            var barcode = ProductItemBarcode.NormalizeForCatalogImport(dto.Barcode ?? entity.Barcode);
            if (string.IsNullOrWhiteSpace(name))
                return Fail<MissingProductDto>(MsgNameRequired);
            if (name.Length > MaxNameLength
                || (dto.Brand?.Trim().Length ?? 0) > MaxShortTextLength
                || (dto.PackageSize?.Trim().Length ?? 0) > MaxShortTextLength
                || (dto.Description?.Trim().Length ?? 0) > MaxDescriptionLength
                || barcode?.Length > ProductItem.BarcodeMaxLength || dto.Price < 0 || dto.Quantity < 0)
                return Fail<MissingProductDto>(MsgInvalid);

            var key = SearchNormalizeHelper.NormalizeNoSpace(name);
            if (string.IsNullOrEmpty(key))
                return Fail<MissingProductDto>(MsgNameRequired);

            if (key != entity.NormalizedName &&
                await _context.MissingProducts.AnyAsync(x => x.StoreId == storeId && x.NormalizedName == key && x.Id != entity.Id))
                return Fail<MissingProductDto>(MsgDuplicateName);

            entity.Name = name;
            entity.NormalizedName = key;
            entity.Brand = Trim(dto.Brand, MaxShortTextLength);
            entity.PackageSize = Trim(dto.PackageSize, MaxShortTextLength);
            entity.Description = Trim(dto.Description, MaxDescriptionLength);
            entity.Barcode = barcode;
            entity.Price = dto.Price;
            entity.Quantity = dto.Quantity;
            MarkEdited(entity);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (IsDuplicateKey(ex))
            {
                return Fail<MissingProductDto>(MsgDuplicateName);
            }

            return new BaseResultDto<MissingProductDto>(true, ToDto(entity));
        }

        public async Task<BaseResultDto<MissingProductDto>> AddPictureAsync(
            long storeId, long id, IFormFile image, string authorizationHeaderValue, CancellationToken cancellationToken)
        {
            var entity = await FindOwnAsync(storeId, id, includePicture: true);
            if (entity == null)
                return Fail<MissingProductDto>(MsgNotFound, 3);

            if (entity.Status != MissingProductStatus.Draft && entity.Status != MissingProductStatus.Rejected)
                return Fail<MissingProductDto>(MsgNotEditable);

            if (entity.Pictures.Count >= MaxPicturesPerRequest)
                return Fail<MissingProductDto>(MsgTooManyPictures);

            if (!await ImageContentValidator.IsAcceptableAsync(image, MaxImageBytes, cancellationToken))
                return Fail<MissingProductDto>(MsgPictureRejected);

            var (ok, pictureId, error) = await _fileClient.UploadAsync(image, authorizationHeaderValue, cancellationToken);
            if (!ok || pictureId == null)
            {
                _logger.LogWarning("MissingProduct picture upload failed for store {StoreId}, item {Id}: {Error}", storeId, id, error);
                return Fail<MissingProductDto>(MsgPictureUploadFailed, 5);
            }

            entity.Pictures.Add(new MissingProductPicture
            {
                MissingProductId = entity.Id,
                PictureId = pictureId.Value,
                SortOrder = entity.Pictures.Count == 0 ? 0 : entity.Pictures.Max(x => x.SortOrder) + 1
            });
            SyncCover(entity);
            MarkEdited(entity);
            await _context.SaveChangesAsync();

            return new BaseResultDto<MissingProductDto>(true, ToDto(await FindOwnAsync(storeId, id, includePicture: true)));
        }

        public async Task<BaseResultDto<MissingProductDto>> RemovePictureAsync(long storeId, long id, long pictureId)
        {
            var entity = await FindOwnAsync(storeId, id, includePicture: true);
            if (entity == null)
                return Fail<MissingProductDto>(MsgNotFound, 3);

            if (entity.Status != MissingProductStatus.Draft && entity.Status != MissingProductStatus.Rejected)
                return Fail<MissingProductDto>(MsgNotEditable);

            var row = entity.Pictures.FirstOrDefault(x => x.PictureId == pictureId);
            if (row == null)
                return Fail<MissingProductDto>(MsgPictureNotFound, 3);

            entity.Pictures.Remove(row);
            _context.MissingProductPictures.Remove(row);
            SyncCover(entity);
            MarkEdited(entity);
            await _context.SaveChangesAsync();

            return new BaseResultDto<MissingProductDto>(true, ToDto(await FindOwnAsync(storeId, id, includePicture: true)));
        }

        private static void SyncCover(MissingProduct entity)
            => entity.PictureId = entity.Pictures.OrderBy(x => x.SortOrder).ThenBy(x => x.Id).FirstOrDefault()?.PictureId;

        public async Task<BaseResultDto<MissingProductDto>> SubmitAsync(long storeId, long id)
        {
            var entity = await FindOwnAsync(storeId, id, includePicture: true);
            if (entity == null)
                return Fail<MissingProductDto>(MsgNotFound, 3);

            if (entity.Status == MissingProductStatus.Submitted)
                return Fail<MissingProductDto>(MsgAlreadySubmitted);
            if (entity.Status != MissingProductStatus.Draft)
                return Fail<MissingProductDto>(MsgNotEditable);

            if (string.IsNullOrWhiteSpace(entity.Name))
                return Fail<MissingProductDto>(MsgNameRequired);
            var isVeterinary = VeterinaryImportPolicy.IsVeterinarySource(entity.Source);
            if (isVeterinary && !await VeterinaryImportPolicy.IsEnabledAsync(_context, storeId))
                return Fail<MissingProductDto>(VeterinaryImportPolicy.DisabledMessage, VeterinaryImportPolicy.DisabledCode);

            if (entity.PictureId == null && !isVeterinary)
                return Fail<MissingProductDto>(MsgPictureRequired);

            var now = DateTime.UtcNow;
            entity.Status = MissingProductStatus.Submitted;
            entity.SubmittedDate = now;
            entity.UpdateDate = now;
            entity.RejectionReason = null;
            await _context.SaveChangesAsync();

            return new BaseResultDto<MissingProductDto>(true, ToDto(entity));
        }

        public async Task<BaseResultDto> DeleteAsync(long storeId, long id)
        {
            var entity = await FindOwnAsync(storeId, id, includePicture: false);
            if (entity == null)
                return new BaseResultDto(false, MsgNotFound, 3);

            if (entity.Status != MissingProductStatus.Draft && entity.Status != MissingProductStatus.Rejected)
                return new BaseResultDto(false, MsgNotEditable, 1);

            _context.MissingProducts.Remove(entity);
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }


        public async Task<BaseResultDto<MissingProductAdminListDto>> SearchAsync(
            MissingProductAdminSearchDto dto, CancellationToken cancellationToken = default)
        {
            dto ??= new MissingProductAdminSearchDto();
            var pageNumber = Math.Max(1, dto.PageNumber);
            var pageSize = Math.Clamp(dto.PageSize <= 0 ? 20 : dto.PageSize, 1, 100);

            var query = _context.MissingProducts.AsQueryable();

            if (!string.IsNullOrWhiteSpace(dto.Status))
            {
                if (!TryParseStatus(dto.Status, out var status))
                    return Fail<MissingProductAdminListDto>(MsgInvalid);
                query = query.Where(x => x.Status == status);
            }
            else
            {
                query = query.Where(x => x.Status != MissingProductStatus.Draft);
            }

            if (dto.StoreId.HasValue)
                query = query.Where(x => x.StoreId == dto.StoreId.Value);

            var q = dto.Q?.Trim();
            if (!string.IsNullOrEmpty(q))
                query = query.Where(x => x.Name.Contains(q) || (x.Brand != null && x.Brand.Contains(q)));

            var oldestFirst = string.Equals(dto.Status, "submitted", StringComparison.OrdinalIgnoreCase);
            if (dto.Continuous && !oldestFirst)
                return Fail<MissingProductAdminListDto>(MsgInvalid);
            var total = !dto.Continuous || !dto.AfterId.HasValue ? await query.CountAsync(cancellationToken) : 0;
            if (dto.Continuous && dto.AfterId is long afterId)
            {
                if (dto.AfterSubmittedAtUtc is DateTime submittedAt)
                    query = query.Where(x => x.SubmittedDate > submittedAt || (x.SubmittedDate == submittedAt && x.Id > afterId));
                else
                    query = query.Where(x => x.SubmittedDate.HasValue || x.Id > afterId);
            }

            var ordered = oldestFirst
                ? query.OrderBy(x => x.SubmittedDate).ThenBy(x => x.Id)
                : query.OrderByDescending(x => x.Id);

            var items = await ordered
                .Include(x => x.Picture)
                .Include(x => x.Pictures).ThenInclude(x => x.Picture)
                .Include(x => x.Store)
                .Skip(dto.Continuous ? 0 : (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue))
                .Take(dto.Continuous ? pageSize + 1 : pageSize)
                .ToListAsync(cancellationToken);

            return new BaseResultDto<MissingProductAdminListDto>(true, new MissingProductAdminListDto
            {
                Items = items.Take(pageSize).Select(ToAdminDto).ToList(),
                Total = total,
                HasMore = dto.Continuous && items.Count > pageSize
            });
        }

        public async Task<BaseResultDto<MissingProductAdminDto>> GetAsync(long id, CancellationToken cancellationToken)
        {
            var entity = await _context.MissingProducts
                .Include(x => x.Picture)
                .Include(x => x.Pictures).ThenInclude(x => x.Picture)
                .Include(x => x.Store)
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (entity == null)
                return Fail<MissingProductAdminDto>(MsgNotFound, 3);

            var dto = ToAdminDto(entity);
            dto.SimilarProducts = await FindSimilarProductsAsync(entity.Name, cancellationToken);
            return new BaseResultDto<MissingProductAdminDto>(true, dto);
        }

        public async Task<BaseResultDto<MissingProductApproveResultDto>> ApproveAsync(long adminUserId, MissingProductApproveDto dto)
        {
            if (dto == null || dto.Id <= 0 || dto.CategoryId <= 0)
                return Fail<MissingProductApproveResultDto>(MsgInvalid);

            string slug;
            try
            {
                slug = SlugNormalizer.Normalize(dto.ProductLabel);
            }
            catch (ValidationException ex)
            {
                return Fail<MissingProductApproveResultDto>(ex.Message);
            }

            if (!await _context.Categories.AnyAsync(x => x.Id == dto.CategoryId))
                return Fail<MissingProductApproveResultDto>("دسته‌بندی انتخاب‌شده معتبر نیست.");
            if (dto.BrandId.HasValue && !await _context.Brands.AnyAsync(x => x.Id == dto.BrandId.Value))
                return Fail<MissingProductApproveResultDto>("برند انتخاب‌شده معتبر نیست.");

            if (dto.PictureId.HasValue && !await _context.Pictures.AnyAsync(x => x.Id == dto.PictureId.Value))
                return Fail<MissingProductApproveResultDto>(MsgInvalid);
            if (dto.Price is < 0 || dto.Quantity is < 0)
                return Fail<MissingProductApproveResultDto>(MsgInvalid);

            var entity = await _context.MissingProducts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dto.Id);
            if (entity == null)
                return Fail<MissingProductApproveResultDto>(MsgNotFound, 3);
            if (entity.Status != MissingProductStatus.Submitted)
                return Fail<MissingProductApproveResultDto>(MsgNotSubmitted);

            var officialName = string.IsNullOrWhiteSpace(dto.Name) ? entity.Name : dto.Name.Trim();
            var barcode = ProductItemBarcode.NormalizeForCatalogImport(dto.Barcode ?? entity.Barcode);
            if (officialName.Length > MaxNameLength || barcode?.Length > ProductItem.BarcodeMaxLength)
                return Fail<MissingProductApproveResultDto>(MsgInvalid);

            var productDto = new ProductDto
            {
                Name = officialName,
                ProductLabel = dto.ProductLabel.Trim(),
                CodeValue = barcode,
                SecondName = dto.SecondName?.Trim(),
                Summary = dto.Summary?.Trim(),
                Description = string.IsNullOrWhiteSpace(dto.Description) ? entity.Description : dto.Description.Trim(),
                CategoryId = dto.CategoryId,
                BrandId = dto.BrandId,
                PictureId = dto.PictureId ?? entity.PictureId,
                StatusId = (long)ProductStatusEnum.ProductStatus_Available,
                TypeId = (long)ProductTypeEnum.ProductType_Product,
                Active = true,
                CreateDate = DateTime.Now,
                UpdateDate = DateTime.Now
            };

            var alreadyReviewed = false;
            var inserted = await _productService.InsertAsyncDto(productDto, async createdProductId =>
            {
                var now = DateTime.UtcNow;
                var claimed = await _context.MissingProducts
                    .Where(x => x.Id == entity.Id && x.Status == MissingProductStatus.Submitted)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, MissingProductStatus.Approved)
                        .SetProperty(x => x.ProductId, createdProductId)
                        .SetProperty(x => x.ReviewedDate, now)
                        .SetProperty(x => x.ReviewedByUserId, adminUserId)
                        .SetProperty(x => x.UpdateDate, now));
                if (claimed == 0)
                {
                    alreadyReviewed = true;
                    throw new InvalidOperationException(MsgNotSubmitted);
                }
            });
            if (!inserted.IsSuccess || inserted.Data == null || inserted.Data.Id <= 0)
            {
                if (alreadyReviewed)
                    return Fail<MissingProductApproveResultDto>(MsgNotSubmitted);
                _logger.LogWarning("MissingProduct {Id} approval failed while creating the catalog product (slug {Slug}).", entity.Id, slug);
                return new BaseResultDto<MissingProductApproveResultDto>(false, inserted.Messages ?? new List<Tuple<string, string>>(), null, 1);
            }

            var productId = inserted.Data.Id;

            try
            {
                var galleryPictureIds = await _context.MissingProductPictures
                    .Where(x => x.MissingProductId == entity.Id)
                    .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
                    .Select(x => x.PictureId)
                    .ToListAsync();

                if (galleryPictureIds.Count > 0)
                {
                    await _context.ProductPictures.AddRangeAsync(galleryPictureIds
                        .Select(pictureId => new ProductPicture { ProductId = productId, PictureId = pictureId }));
                    await _context.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "MissingProduct {Id}: copying pictures to product {ProductId} failed.", entity.Id, productId);
            }

            var productItemId = await TryCreateStoreItemAsync(entity.Id, entity.StoreId, productId,
                dto.Price ?? entity.Price, dto.Quantity ?? entity.Quantity, barcode);

            await NotifyStoreAsync(entity.StoreId, PushTypeEnum.PushMissingProductApproved, officialName, productId.ToString());

            return new BaseResultDto<MissingProductApproveResultDto>(true, new MissingProductApproveResultDto
            {
                ProductId = productId,
                StoreItemCreated = productItemId.HasValue,
                ProductItemId = productItemId
            });
        }

        public async Task<BaseResultDto<MissingProductAdminDto>> RejectAsync(long adminUserId, MissingProductRejectDto dto)
        {
            var reason = dto?.Reason?.Trim();
            if (dto == null || dto.Id <= 0 || string.IsNullOrWhiteSpace(reason) || reason.Length > MaxReasonLength)
                return Fail<MissingProductAdminDto>("دلیل رد لازم است (حداکثر ۵۰۰ کاراکتر).");

            var entity = await _context.MissingProducts.AsNoTracking()
                .Include(x => x.Picture).Include(x => x.Store)
                .FirstOrDefaultAsync(x => x.Id == dto.Id);
            if (entity == null)
                return Fail<MissingProductAdminDto>(MsgNotFound, 3);
            if (entity.Status != MissingProductStatus.Submitted)
                return Fail<MissingProductAdminDto>(MsgNotSubmitted);

            var now = DateTime.UtcNow;
            var updated = await _context.MissingProducts
                .Where(x => x.Id == entity.Id && x.Status == MissingProductStatus.Submitted)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, MissingProductStatus.Rejected)
                    .SetProperty(x => x.RejectionReason, reason)
                    .SetProperty(x => x.ReviewedDate, now)
                    .SetProperty(x => x.ReviewedByUserId, adminUserId)
                    .SetProperty(x => x.UpdateDate, now));
            if (updated == 0)
                return Fail<MissingProductAdminDto>(MsgNotSubmitted);

            entity.Status = MissingProductStatus.Rejected;
            entity.RejectionReason = reason;
            entity.ReviewedDate = now;
            entity.ReviewedByUserId = adminUserId;
            entity.UpdateDate = now;
            await NotifyStoreAsync(entity.StoreId, PushTypeEnum.PushMissingProductRejected, entity.Name, reason);

            return new BaseResultDto<MissingProductAdminDto>(true, ToAdminDto(entity));
        }

        public async Task<BaseResultDto<MissingProductApproveResultDto>> LinkAsync(long adminUserId, MissingProductLinkDto dto)
        {
            if (dto == null || dto.Id <= 0 || dto.ProductId <= 0 || dto.Price is < 0 || dto.Quantity is < 0)
                return Fail<MissingProductApproveResultDto>(MsgInvalid);

            var product = await _context.Products.AsNoTracking()
                .Where(x => x.Id == dto.ProductId && x.Active && !x.Deleted)
                .Select(x => new { x.Id, x.Name })
                .FirstOrDefaultAsync();
            if (product == null)
                return Fail<MissingProductApproveResultDto>(Resource.Notification.MissingProductLinkTargetInvalid);

            var entity = await _context.MissingProducts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dto.Id);
            if (entity == null)
                return Fail<MissingProductApproveResultDto>(MsgNotFound, 3);
            if (entity.Status != MissingProductStatus.Submitted)
                return Fail<MissingProductApproveResultDto>(MsgNotSubmitted);

            var now = DateTime.UtcNow;
            var claimed = await _context.MissingProducts
                .Where(x => x.Id == entity.Id && x.Status == MissingProductStatus.Submitted)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, MissingProductStatus.Approved)
                    .SetProperty(x => x.ProductId, product.Id)
                    .SetProperty(x => x.ReviewedDate, now)
                    .SetProperty(x => x.ReviewedByUserId, adminUserId)
                    .SetProperty(x => x.UpdateDate, now));
            if (claimed == 0)
                return Fail<MissingProductApproveResultDto>(MsgNotSubmitted);

            var barcode = ProductItemBarcode.NormalizeForCatalogImport(entity.Barcode);
            var existingItems = await _context.ProductItems
                .Where(x => x.ProductId == product.Id && x.StoreId == entity.StoreId && !x.Deleted)
                .OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.Barcode })
                .ToListAsync();
            var existingItem = existingItems.FirstOrDefault(x => barcode != null &&
                string.Equals(x.Barcode, barcode, StringComparison.OrdinalIgnoreCase)) ?? existingItems.FirstOrDefault();
            long? productItemId = existingItem?.Id;
            var created = false;
            if (productItemId.HasValue)
            {
                // A request identifies the product. A store with multiple offers may have different barcodes per variant.
                if (existingItems.Count == 1 && existingItem.Barcode == null && barcode != null)
                {
                    await _context.ProductItems
                        .Where(x => x.Id == existingItem.Id && !x.Deleted && x.Barcode == null)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Barcode, barcode));
                }

                await _context.MissingProducts
                    .Where(x => x.Id == entity.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ProductItemId, productItemId));
            }
            else
            {
                productItemId = await TryCreateStoreItemAsync(entity.Id, entity.StoreId, product.Id,
                    dto.Price ?? entity.Price, dto.Quantity ?? entity.Quantity, barcode);
                created = productItemId.HasValue;
            }

            await NotifyStoreAsync(entity.StoreId, PushTypeEnum.PushMissingProductApproved, product.Name, product.Id.ToString());

            return new BaseResultDto<MissingProductApproveResultDto>(true, new MissingProductApproveResultDto
            {
                ProductId = product.Id,
                StoreItemCreated = created,
                ProductItemId = productItemId
            });
        }

        private async Task<long?> TryCreateStoreItemAsync(long missingProductId, long storeId, long productId, long? price, int? quantity, string barcode)
        {
            if (price is not > 0)
                return null;

            try
            {
                var itemResult = await _productItemService.InsertOrUpdateAsync(new ProductItemListUpdateDto
                {
                    StoreId = storeId,
                    ProductId = productId,
                    ProductItems = new List<ProductItemDto>
                    {
                        new() { BasePrice = price.Value, Quantity = quantity ?? 0, Active = true, Warranty = "", Barcode = barcode }
                    }
                });

                if (!itemResult.IsSuccess)
                {
                    _logger.LogWarning("MissingProduct {Id}: catalog product {ProductId} is set but the store item was not created.", missingProductId, productId);
                    return null;
                }

                var productItemId = await _context.ProductItems
                    .Where(x => x.ProductId == productId && x.StoreId == storeId && !x.Deleted)
                    .Select(x => (long?)x.Id)
                    .FirstOrDefaultAsync();
                await _context.MissingProducts
                    .Where(x => x.Id == missingProductId)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ProductItemId, productItemId));
                return productItemId;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "MissingProduct {Id}: creating the store item for product {ProductId} failed.", missingProductId, productId);
                return null;
            }
        }

        private async Task NotifyStoreAsync(long storeId, PushTypeEnum type, string token1, string token2)
        {
            try
            {
                var userIds = await _context.Stores.AsNoTracking()
                    .Where(store => store.Id == storeId)
                    .SelectMany(store => store.Users)
                    .Where(user => !user.Deleted && !user.Locked)
                    .Select(user => user.Id)
                    .Distinct()
                    .ToListAsync();
                foreach (var userId in userIds)
                {
                    try { await _pushService.SendPushAsync(type, userId, token1: token1, token2: token2); }
                    catch (Exception ex) { _logger.LogWarning(ex, "MissingProduct push {Type} failed for user {UserId}.", type, userId); }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "MissingProduct push {Type} failed for store {StoreId}.", type, storeId);
            }
        }


        private async Task<MissingProduct> FindOwnAsync(long storeId, long id, bool includePicture)
        {
            if (storeId <= 0 || id <= 0)
                return null;

            var query = _context.MissingProducts.AsTracking().Where(x => x.Id == id && x.StoreId == storeId);
            if (includePicture)
                query = query.Include(x => x.Picture).Include(x => x.Pictures).ThenInclude(x => x.Picture);
            return await query.FirstOrDefaultAsync();
        }

        private static void MarkEdited(MissingProduct entity)
        {
            entity.UpdateDate = DateTime.UtcNow;
            if (entity.Status == MissingProductStatus.Rejected)
            {
                entity.Status = MissingProductStatus.Draft;
                entity.RejectionReason = null;
            }
        }

        private async Task<List<MissingProductSimilarProductDto>> FindSimilarProductsAsync(string name, CancellationToken cancellationToken)
        {
            try
            {
                var request = new SearchRequestDto
                {
                    Q = name,
                    ProductCount = SimilarProductCount,
                    BrandCount = 0, CategoryCount = 0, FeatureCount = 0,
                    AssistanceCount = 0, StoreCount = 0, PansionCount = 0, ClinicCount = 0, CoachCount = 0, GroomerCount = 0,
                    TotalCount = SimilarProductCount,
                    EnableFuzzy = true
                };
                request.Q = SearchNormalizeHelper.Normalize(request.Q);
                request.ClampCounts();
                request.SearchTerms = SearchNormalizeHelper.BuildTerms(request.Q, request.EnableFuzzy);
                if (string.IsNullOrWhiteSpace(request.Q) || request.Q.Length < 2)
                    return new List<MissingProductSimilarProductDto>();

                var ids = (await _productService.SearchCatalogProductIdsAsync(request, cancellationToken) ?? new List<long>())
                    .Distinct().Take(SimilarProductCount).ToList();
                if (ids.Count == 0)
                    return new List<MissingProductSimilarProductDto>();

                var products = await _context.Products
                    .Include(p => p.Brand).Include(p => p.Picture)
                    .Where(p => ids.Contains(p.Id) && p.Active && !p.Deleted)
                    .ToListAsync(cancellationToken);

                return ids.Select(id => products.FirstOrDefault(p => p.Id == id))
                    .Where(p => p != null)
                    .Select(p => new MissingProductSimilarProductDto
                    {
                        ProductId = p.Id,
                        Name = p.Name,
                        BrandName = p.Brand?.Name,
                        PictureUrl = PictureUrl(p.Picture)
                    })
                    .ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "MissingProduct similar-product lookup failed.");
                return new List<MissingProductSimilarProductDto>();
            }
        }

        private static bool IsDuplicateKey(DbUpdateException exception)
            => exception.InnerException is SqlException { Number: 2601 or 2627 };

        private static string Trim(string value, int maxLength)
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed))
                return null;
            return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
        }

        private static bool TryParseStatus(string value, out MissingProductStatus status)
            => Enum.TryParse(value?.Trim(), ignoreCase: true, out status) && Enum.IsDefined(status);

        private static string PictureUrl(Picture picture)
            => picture == null ? null : $"{picture.Url}/{picture.Name}";

        private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

        private static MissingProductDto ToDto(MissingProduct entity)
        {
            var dto = new MissingProductDto();
            FillDto(dto, entity);
            return dto;
        }

        private static MissingProductAdminDto ToAdminDto(MissingProduct entity)
        {
            var dto = new MissingProductAdminDto
            {
                StoreId = entity.StoreId,
                StoreName = entity.Store?.Name,
                ProductItemId = entity.ProductItemId,
                SubmittedAtUtc = entity.SubmittedDate.HasValue ? Utc(entity.SubmittedDate.Value) : null,
                ReviewedAtUtc = entity.ReviewedDate.HasValue ? Utc(entity.ReviewedDate.Value) : null
            };
            FillDto(dto, entity);
            return dto;
        }

        private static void FillDto(MissingProductDto dto, MissingProduct entity)
        {
            dto.Id = entity.Id;
            dto.Name = entity.Name;
            dto.Brand = entity.Brand;
            dto.PackageSize = entity.PackageSize;
            dto.Description = entity.Description;
            dto.Barcode = entity.Barcode;
            dto.Price = entity.Price;
            dto.Quantity = entity.Quantity;
            dto.PictureUrl = PictureUrl(entity.Picture);
            dto.Pictures = entity.Pictures == null
                ? new List<MissingProductPictureDto>()
                : entity.Pictures
                    .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
                    .Select(x => new MissingProductPictureDto { PictureId = x.PictureId, PictureUrl = PictureUrl(x.Picture) })
                    .ToList();
            dto.Status = entity.Status.ToString().ToLowerInvariant();
            dto.RejectionReason = entity.Status == MissingProductStatus.Rejected ? entity.RejectionReason : null;
            dto.Source = entity.Source;
            dto.CreatedAtUtc = Utc(entity.CreateDate);
            dto.ProductId = entity.ProductId;
        }

        private static BaseResultDto<T> Fail<T>(string message, int code = 1)
            => new(false, message, default, code);
    }
}
