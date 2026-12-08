using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.ProductSrvs.ProductStockAlertSrv.Dto;
using Application.Services.ProductSrvs.ProductStockAlertSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ProductSrvs.ProductStockAlertSrv
{
    public class ProductStockAlertService : IProductStockAlertService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper _mapper;
        private readonly IPushNotificationService _pushNotificationService;

        public ProductStockAlertService(
            IDataBaseContext context,
            IMapper mapper,
            IPushNotificationService pushNotificationService)
        {
            _context = context;
            _mapper = mapper;
            _pushNotificationService = pushNotificationService;
        }

        public ProductStockAlertSearchDto SearchDto(ProductStockAlertInputDto dto)
        {
            var query = _context.ProductStockAlerts
                .AsNoTracking()
                .Include(item => item.Product)
                .Where(item => item.UserId == dto.UserId);

            if (dto.ProductId.HasValue)
                query = query.Where(item => item.ProductId == dto.ProductId.Value);

            return new ProductStockAlertSearchDto(dto, query.OrderByDescending(item => item.Id), _mapper);
        }

        public async Task<BaseResultDto<ProductStockAlertDto>> SubscribeAsync(ProductStockAlertDto dto)
        {
            if (dto.ProductId <= 0 || dto.UserId <= 0)
                return new BaseResultDto<ProductStockAlertDto>(false, Resource.Notification.ProductStockAlertProductIdIsInvalid, dto);

            var product = await _context.Products
                .Where(item => item.Id == dto.ProductId && item.Active && !item.Deleted)
                .Select(item => new { item.Id, item.Name })
                .FirstOrDefaultAsync();
            if (product == null)
                return new BaseResultDto<ProductStockAlertDto>(false, Resource.Notification.NothingFound, dto);

            await using var transaction = await _context.BeginTransactionAsync();
            await _context.AcquireTransactionLockAsync($"product-stock-alert:{dto.UserId}:{dto.ProductId}");
            var alert = await _context.ProductStockAlerts.AsTracking()
                .Where(item => item.UserId == dto.UserId && item.ProductId == dto.ProductId)
                .OrderByDescending(item => item.IsActive)
                .ThenByDescending(item => item.Id)
                .FirstOrDefaultAsync();

            if (alert?.IsActive == true)
                return new BaseResultDto<ProductStockAlertDto>(true, _mapper.Map<ProductStockAlertDto>(alert));

            if (alert == null)
            {
                alert = new ProductStockAlert
                {
                    UserId = dto.UserId,
                    ProductId = dto.ProductId
                };
                _context.ProductStockAlerts.Add(alert);
            }

            alert.IsActive = true;
            alert.NotifiedDate = null;
            alert.NotifiedStoreId = null;
            alert.CreateDate = DateTime.Now;
            await QueuePetShopNotificationsAsync(product.Id, product.Name, alert.CreateDate);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return new BaseResultDto<ProductStockAlertDto>(true, _mapper.Map<ProductStockAlertDto>(alert));
        }

        private async Task QueuePetShopNotificationsAsync(long productId, string productName, DateTime requestedAt)
        {
            var patternId = await _context.PushPatterns
                .Where(pattern => pattern.PushType.Label == nameof(PushTypeEnum.PushPetShopStockRequest) && pattern.IsActive &&
                    !_context.PushSettings.Any(setting => setting.PushPatternId == pattern.Id && !setting.IsEnabled))
                .Select(pattern => (long?)pattern.Id)
                .FirstOrDefaultAsync();
            if (!patternId.HasValue)
                return;

            var petShops = _context.Stores.Where(store => store.TypeId == (long)StoreTypeEnum.StoreType_PetShop &&
                store.Active && store.Approved && !store.Deleted);
            var staff = petShops.SelectMany(store => store.Users)
                .Where(user => !user.Deleted && !user.Locked).Select(user => user.Id);
            var owners = petShops.Where(store => store.ProviderId.HasValue && !store.Provider.Deleted &&
                    !store.Provider.User.Deleted && !store.Provider.User.Locked)
                .Select(store => store.Provider.UserId);
            var recipientIds = await staff.Union(owners).ToListAsync();

            var productIdToken = productId.ToString(CultureInfo.InvariantCulture);
            _context.PushNotifications.AddRange(recipientIds.Select(userId => new PushNotification
            {
                UserId = userId,
                PushPatternId = patternId.Value,
                CreateDate = requestedAt,
                Token1 = productIdToken,
                Token2 = productName
            }));
        }

        public async Task<BaseResultDto> UnsubscribeAsync(ProductStockAlertDto dto)
        {
            var alerts = await _context.ProductStockAlerts.AsTracking()
                .Where(item => item.UserId == dto.UserId && item.ProductId == dto.ProductId && item.IsActive)
                .ToListAsync();

            if (alerts.Count == 0)
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            foreach (var alert in alerts)
                alert.IsActive = false;

            await _context.SaveChangesAsync();
            return new BaseResultDto(true, Resource.Notification.Success);
        }

        public async Task NotifyRestockedAsync(long productId, long storeId)
        {
            if (productId <= 0 || storeId <= 0)
                return;

            var product = await _context.Products
                .AsNoTracking()
                .Where(item => item.Id == productId)
                .Select(item => new { item.Id, item.Name })
                .FirstOrDefaultAsync();
            var store = await _context.Stores
                .AsNoTracking()
                .Where(item => item.Id == storeId)
                .Select(item => new { item.Id, item.Name })
                .FirstOrDefaultAsync();

            if (product == null || store == null)
                return;

            var alerts = await _context.ProductStockAlerts.AsTracking()
                .Include(item => item.User)
                .Where(item => item.ProductId == productId && item.IsActive)
                .ToListAsync();
            if (alerts.Count == 0)
                return;

            foreach (var alert in alerts)
            {
                alert.IsActive = false;
                alert.NotifiedDate = DateTime.Now;
                alert.NotifiedStoreId = storeId;
            }

            await _context.SaveChangesAsync();

            foreach (var alert in alerts)
            {
                await _pushNotificationService.SendPushAsync(
                    PushTypeEnum.PushProductStockAvailable,
                    alert.UserId,
                    token1: alert.User?.FirstName,
                    token2: product.Name,
                    token3: store.Name,
                    token4: product.Id.ToString());
            }
        }
    }
}
