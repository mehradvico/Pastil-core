using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.ProductSrvs.MissingProductSrv.Dto;
using Application.Services.ProductSrvs.MissingProductSrv.Iface;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ProductSrvs.MissingProductSrv
{
    public class MissingProductBulkReviewService(
        IDataBaseContext context,
        IServiceScopeFactory scopes,
        ILogger<MissingProductBulkReviewService> logger)
    {
        private const int MaxItems = 50;
        private const string BatchSizeMessage = "در هر عملیات بین ۱ تا ۵۰ درخواست انتخاب کنید.";

        public async Task<BaseResultDto<List<MissingProductBulkReviewItemDto>>> ApproveAsync(
            long adminId, MissingProductBulkApproveDto input, CancellationToken cancellationToken)
        {
            var items = input?.Items;
            if (items == null || items.Count == 0 || items.Count > MaxItems || items.Any(item => item == null || item.Id <= 0))
                return Failed(BatchSizeMessage);
            if (items.Any(item => item.CategoryId <= 0))
                return Failed("دسته‌بندی همهٔ محصولات را مشخص کنید.");

            var categoryByRequest = items.GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First().CategoryId);
            if (categoryByRequest.Count != items.Count)
                return Failed("هر درخواست را یک بار انتخاب کنید.");

            var categoryIds = categoryByRequest.Values.Distinct().ToArray();
            if (await context.Categories.CountAsync(x => categoryIds.Contains(x.Id), cancellationToken) != categoryIds.Length)
                return Failed("یکی از دسته‌بندی‌های انتخاب‌شده معتبر نیست.");

            var ids = categoryByRequest.Keys.ToArray();
            var reportedBrands = await context.MissingProducts
                .Where(x => ids.Contains(x.Id) && x.Status == MissingProductStatus.Submitted && x.Brand != null)
                .ToDictionaryAsync(x => x.Id, x => x.Brand.Trim(), cancellationToken);
            var brandNames = reportedBrands.Values.Where(x => x.Length > 0).Distinct().ToArray();
            var brands = brandNames.Length == 0
                ? new List<Brand>()
                : await context.Brands.Where(x => brandNames.Contains(x.Name) || brandNames.Contains(x.SecondName))
                    .ToListAsync(cancellationToken);

            return await ReviewAsync(ids, async (service, id) =>
            {
                long? brandId = null;
                if (reportedBrands.TryGetValue(id, out var brand))
                {
                    var matches = brands.Where(x => string.Equals(x.Name, brand, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(x.SecondName, brand, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
                    if (matches.Length == 1)
                        brandId = matches[0].Id;
                }

                return await service.ApproveAsync(adminId, new MissingProductApproveDto
                {
                    Id = id,
                    CategoryId = categoryByRequest[id],
                    BrandId = brandId,
                    ProductLabel = $"catalog-{Guid.NewGuid():N}"
                });
            }, cancellationToken);
        }

        public async Task<BaseResultDto<List<MissingProductBulkReviewItemDto>>> RejectAsync(
            long adminId, MissingProductBulkRejectDto input, CancellationToken cancellationToken)
        {
            var ids = input?.Ids;
            if (ids == null || ids.Count == 0 || ids.Count > MaxItems || ids.Any(id => id <= 0))
                return Failed(BatchSizeMessage);
            var reason = input.Reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
                return Failed("دلیل رد لازم است (حداکثر ۵۰۰ کاراکتر).");

            return await ReviewAsync(ids.Distinct().ToArray(),
                async (service, id) => await service.RejectAsync(adminId, new MissingProductRejectDto { Id = id, Reason = reason }),
                cancellationToken);
        }

        private async Task<BaseResultDto<List<MissingProductBulkReviewItemDto>>> ReviewAsync(
            IReadOnlyList<long> ids, Func<IMissingProductService, long, Task<BaseResultDto>> review, CancellationToken cancellationToken)
        {
            var results = new List<MissingProductBulkReviewItemDto>(ids.Count);
            foreach (var id in ids)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Keep rows independent so a rolled-back catalog insert cannot affect the next row.
                await using var scope = scopes.CreateAsyncScope();
                var result = new MissingProductBulkReviewItemDto { Id = id };
                try
                {
                    var response = await review(scope.ServiceProvider.GetRequiredService<IMissingProductService>(), id);
                    result.Succeeded = response.IsSuccess;
                    if (!result.Succeeded)
                        result.Message = response.Messages?.FirstOrDefault()?.Item1 ?? "بررسی این درخواست انجام نشد.";
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Bulk catalog review failed for missing product {Id}.", id);
                    result.Message = "بررسی این درخواست انجام نشد.";
                }

                results.Add(result);
            }

            var failedIds = results.Where(x => !x.Succeeded).Select(x => x.Id).ToArray();
            if (failedIds.Length > 0)
            {
                var pendingIds = (await context.MissingProducts
                    .Where(x => failedIds.Contains(x.Id) && x.Status == MissingProductStatus.Submitted)
                    .Select(x => x.Id).ToListAsync(cancellationToken)).ToHashSet();
                foreach (var item in results)
                    item.StillPending = pendingIds.Contains(item.Id);
            }
            return new BaseResultDto<List<MissingProductBulkReviewItemDto>>(true, results);
        }

        private static BaseResultDto<List<MissingProductBulkReviewItemDto>> Failed(string message)
            => new(false, message, null);
    }
}
