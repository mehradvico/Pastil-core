using Application.Common.Security;
using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Enumerable.Message;
using Application.Common.Helpers;
using Application.Common.Helpers.Iface;
using Application.Common.Service;
using Application.Services.Accounting.ScoreTransactionSrv.Iface;
using Application.Services.Accounting.UserProductSrv.Iface;
using Application.Services.Accounting.UserSrv.Iface;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Order.ProductOrderOrderSrv.Dto;
using Application.Services.Order.ProductOrderSrv.Dto;
using Application.Services.Order.ProductOrderSrv.Iface;
using Application.Services.Order.PaymentSrv;
using Application.Services.Order.RebateSrv.Iface;
using Application.Services.Order.ShippingSrv.Iface;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Application.Services.ProductSrvs.ProductSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Application.Services.Setting.CodeSrv;
using Application.Services.Setting.CodeSrv.Iface;
using Application.Services.Setting.MessageSenderSrv.Iface;
using Application.Services.Setting.NoticeSrv;
using Application.Services.Setting.NoticeSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Entities.Entities.ShippingField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PersianDate.Standard;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;


namespace Application.Services.Order.ProductOrderSrv
{
    public class ProductOrderService : CommonSrv<ProductOrder, ProductOrderDto>, IProductOrderService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IUserService _userService;
        private readonly IProductService _productService;
        private readonly IRebateService _rebateService;
        private readonly IMessageSenderService _messageSenderService;
        private readonly IWalletService _walletService;
        private readonly IAdminSettingHelper _adminSettingHelperService;
        private readonly IUserProductService _userProductService;
        private readonly INoticeService _notificationService;
        private readonly IPushNotificationService _pushNotificationService;
        private readonly ICodeService _codeService;
        private readonly IScoreTransactionService _scoreService;
        private readonly IClubPointIntegrationService _clubPointIntegrationService;
        private readonly IShipmentService _shipmentService;
        private readonly IProductOrderAdjustmentService _adjustments;
        private readonly ILogger<ProductOrderService> _logger;
        private readonly Application.Common.PostCommit.IPostCommitQueue _postCommit;
        private readonly IProductOrderRegisteredNotifier _registeredNotifier;

        public ProductOrderService(IDataBaseContext _context, IPushNotificationService pushNotificationService, IUserProductService userProductService,
            INoticeService notificationService, IMapper mapper, ICodeService codeService, IAdminSettingHelper adminSettingHelper, IWalletService walletService,
            IUserService userService, IProductService productService, IRebateService rebateService, IScoreTransactionService scoreService,
            IMessageSenderService messageSenderService,
            IClubPointIntegrationService clubPointIntegrationService,
            IShipmentService shipmentService,
            IProductOrderAdjustmentService adjustments,
            ILogger<ProductOrderService> logger,
            Application.Common.PostCommit.IPostCommitQueue postCommit,
            IProductOrderRegisteredNotifier registeredNotifier) : base(_context, mapper)
        {
            this._postCommit = postCommit;
            this._registeredNotifier = registeredNotifier;
            this._context = _context;
            this.mapper = mapper;
            this._userService = userService;
            this._productService = productService;
            this._rebateService = rebateService;
            this._messageSenderService = messageSenderService;
            this._walletService = walletService;
            this._adminSettingHelperService = adminSettingHelper;
            this._userProductService = userProductService;
            this._notificationService = notificationService;
            this._pushNotificationService = pushNotificationService;
            this._codeService = codeService;
            this._scoreService = scoreService;
            this._clubPointIntegrationService = clubPointIntegrationService;
            this._shipmentService = shipmentService;
            this._adjustments = adjustments;
            this._logger = logger;
        }
        public async Task<BaseResultDto> FindAsyncVDto(string id, long? userId = null)
        {
            var query = _context.ProductOrders.Include(s => s.User).Include(s => s.Address).Include(s => s.ProductOrderState)
                .Include(s => s.ProductOrderStatus).Include(s => s.PaymentType).Include(s => s.ProductOrderStores).ThenInclude(s => s.ProductOrderItems)
                .Include(s => s.ProductOrderStores).ThenInclude(s => s.Store).ThenInclude(s => s.Picture)
                .Include(s => s.ProductOrderStores).ThenInclude(s => s.Delivery)
                .Include(s => s.ProductOrderStores).ThenInclude(s => s.Shipment)
                .Where(s => !s.Deleted && (s.Id == id || (userId != null && s.OrderCode == id)));
            if (userId.HasValue)
                query = query.Where(s => s.UserId == userId.Value);
            var item = await query.FirstOrDefaultAsync();
            if (item != null)
            {
                var vdto = mapper.Map<ProductOrderVDto>(item);
                if (vdto.ProductOrderStores != null)
                    foreach (var orderStore in vdto.ProductOrderStores)
                        if (!userId.HasValue || !Application.Services.Order.ShippingSrv.ShipmentLifecycleRules.IsCodeVisible(orderStore.ShipmentStatus))
                            orderStore.ShipmentDeliveryCode = null;
                if (!userId.HasValue)
                    await FillAdminTimelineDatesAsync(item, vdto);
                return new BaseResultDto<ProductOrderVDto>(true, data: vdto);
            }
            return new BaseResultDto(false, val: Resource.Notification.ResourceNotFind);
        }

        private async Task FillAdminTimelineDatesAsync(ProductOrder order, ProductOrderVDto vdto)
        {
            try
            {
                if (order.IsPaid)
                {
                    var shipmentCreated = order.ProductOrderStores?
                        .Where(store => store.Shipment != null)
                        .Select(store => (DateTime?)store.Shipment.CreatedAtUtc)
                        .OrderBy(value => value)
                        .FirstOrDefault();
                    if (shipmentCreated.HasValue)
                        vdto.PaidDate = DateTime.SpecifyKind(shipmentCreated.Value, DateTimeKind.Utc);
                    else
                    {
                        vdto.PaidDate = await _context.Payments.AsNoTracking()
                            .Where(payment => payment.ProductOrderId == order.Id && payment.IsSuccess == true)
                            .OrderBy(payment => payment.CreateDate)
                            .Select(payment => (DateTime?)payment.CreateDate)
                            .FirstOrDefaultAsync();
                        vdto.PaidDate ??= await _context.Wallets.AsNoTracking()
                            .Where(wallet => wallet.ProductOrderId == order.Id && !wallet.IsIncrease && !wallet.Deleted)
                            .OrderBy(wallet => wallet.CreateDate)
                            .Select(wallet => (DateTime?)wallet.CreateDate)
                            .FirstOrDefaultAsync();
                    }
                }

                var canceledLabel = ProductOrderStateEnum.ProductOrderState_Canceled.ToString();
                if (order.ProductOrderState?.Label == canceledLabel)
                {
                    if (vdto.CancelledDate == null)
                    {
                        var ledger = ProductOrderAdjustmentRules.CancelRefundLedgerName(order.Id);
                        vdto.CancelledDate = await _context.Wallets.AsNoTracking()
                            .Where(wallet => wallet.Name == ledger && !wallet.Deleted)
                            .OrderBy(wallet => wallet.CreateDate)
                            .Select(wallet => (DateTime?)wallet.CreateDate)
                            .FirstOrDefaultAsync();
                    }
                    if (order.CancelledStoreId.HasValue)
                        vdto.CancelledStoreName = await _context.Stores.AsNoTracking()
                            .Where(store => store.Id == order.CancelledStoreId.Value)
                            .Select(store => store.Name)
                            .FirstOrDefaultAsync();
                }
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Admin timeline dates for order {OrderId} failed.", order.Id);
            }
        }

        public override async Task<BaseResultDto<ProductOrderDto>> InsertAsyncDto(ProductOrderDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<ProductOrderDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                {
                    return modelCheker;
                }
                else
                {
                    var item = mapper.Map<ProductOrder>(dto);
                    DateTime justNow = DateTime.UtcNow;
                    item.CreateDate = DateTime.Now;
                    item.Id = justNow.ToFa("yyyy") + justNow.ToFa("MM") + justNow.ToFa("dd") + justNow.ToString("HHmmssff");
                    item.OrderCode = PaymentCodeGenerator.Create(
                        PaymentCallbackTypeEnum.ProductOrder,
                        item.CreateDate,
                        await _context.GetNextBusinessCodeNumberAsync());

                    var requested = (item.ProductOrderStores ?? new List<ProductOrderStore>())
                        .SelectMany(store => store.ProductOrderItems ?? new List<ProductOrderItem>())
                        .GroupBy(orderItem => orderItem.ProductItemId)
                        .ToDictionary(group => group.Key, group => group.Sum(orderItem => orderItem.Count));

                    await using var transaction = await _context.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
                    foreach (var productItemId in requested.Keys.OrderBy(id => id))
                    {
                        await _context.AcquireTransactionLockAsync($"stock-product-item:{productItemId}");
                    }

                    var itemIds = requested.Keys.ToList();
                    var quantities = await _context.ProductItems.AsNoTracking()
                        .Where(productItem => itemIds.Contains(productItem.Id))
                        .ToDictionaryAsync(productItem => productItem.Id, productItem => productItem.Quantity);

                    var holdCutoff = DateTime.Now.AddMinutes(-StockReservation.HoldMinutes);
                    var heldRows = await _context.ProductOrderItems.AsNoTracking()
                        .Where(orderItem => itemIds.Contains(orderItem.ProductItemId)
                            && !orderItem.Deleted
                            && !orderItem.ProductOrderStore.ProductOrder.IsPaid
                            && !orderItem.ProductOrderStore.ProductOrder.Deleted
                            && orderItem.ProductOrderStore.ProductOrder.CreateDate > holdCutoff
                            && orderItem.ProductOrderStore.ProductOrder.UserId != dto.UserId
                            && !(_context.Payments.Any(payment =>
                                    (payment.ProductOrderId == orderItem.ProductOrderStore.ProductOrderId
                                        || payment.CallBackId == orderItem.ProductOrderStore.ProductOrderId)
                                    && payment.IsSuccess == false)
                                && !_context.Payments.Any(payment =>
                                    (payment.ProductOrderId == orderItem.ProductOrderStore.ProductOrderId
                                        || payment.CallBackId == orderItem.ProductOrderStore.ProductOrderId)
                                    && payment.IsSuccess == null)))
                        .GroupBy(orderItem => orderItem.ProductItemId)
                        .Select(group => new { ProductItemId = group.Key, Held = group.Sum(orderItem => orderItem.Count) })
                        .ToListAsync();
                    var heldByOthers = heldRows.ToDictionary(row => row.ProductItemId, row => row.Held);

                    var shortages = StockReservation.FindShortages(requested, quantities, heldByOthers);
                    if (shortages.Count > 0)
                    {
                        await transaction.RollbackAsync();
                        _logger.LogInformation("ProductOrder rejected for user {UserId}: insufficient available stock for product items {ProductItemIds}", dto.UserId, string.Join(",", shortages));
                        return new BaseResultDto<ProductOrderDto>(false, Resource.Notification.TheNumberIsMoreThanStock, dto);
                    }

                    await _context.ProductOrders.AddAsync(item);

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                    return new BaseResultDto<ProductOrderDto>(true, mapper.Map<ProductOrderDto>(item));
                }

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "ProductOrder insert failed for userId {UserId}, paymentPrice {PaymentPrice}, storeCount {StoreCount}", dto.UserId, dto.PaymentPrice, dto.ProductOrderStores?.Count ?? 0);
                var detail = ex.InnerException?.Message ?? ex.Message;
                return new BaseResultDto<ProductOrderDto>(isSuccess: false, val1: Resource.Notification.Unsuccess, val2: detail, data: dto);
            }
        }

        public ProductOrderSearchDto Search(ProductOrderInputDto baseSearchDto, bool paidOnly = false, bool customerDeliveryCodes = false)
        {
            var query = _context.ProductOrders.Include(s => s.Rebate).Include(s => s.Address).Include(s => s.DeliveryType).Include(s => s.PaymentType)
                .Include(s => s.User).Include(s => s.ProductOrderState).Include(s => s.ProductOrderStatus).Include(s => s.PaymentType)
                .Include(s => s.ProductOrderStores).ThenInclude(s => s.Store)
                .Include(s => s.ProductOrderStores).ThenInclude(s => s.ProductOrderItems)
                .Include(s => s.ProductOrderStores).ThenInclude(s => s.Delivery)
                .Include(s => s.ProductOrderStores).ThenInclude(s => s.Shipment)
                .Where(s => s.Deleted == false).AsQueryable();

            if (paidOnly)
                query = query.Where(s => s.IsPaid);

            if (baseSearchDto.UserId.HasValue)
            {
                query = query.Where(s => s.UserId.Equals(baseSearchDto.UserId));
            }
            if (baseSearchDto.StoreId.HasValue)
            {
                query = query.Where(s => s.ProductOrderStores.Any(m => m.StoreId == baseSearchDto.StoreId.Value));
            }
            if (baseSearchDto.ProductOrderStateEnum.HasValue)
            {
                query = query.Where(s => s.ProductOrderState.Label.Equals(baseSearchDto.ProductOrderStateEnum.ToString()));
            }
            if (baseSearchDto.ProductOrderStatusEnum.HasValue)
            {
                query = query.Where(s => s.ProductOrderStatus.Label.Equals(baseSearchDto.ProductOrderStatusEnum.ToString()));
            }
            if (baseSearchDto.UserDelivery.HasValue)
            {
                var sendLabel = ProductOrderStatusEnum.ProductOrderStatus_Send.ToString();
                var canceledLabel = ProductOrderStateEnum.ProductOrderState_Canceled.ToString();
                query = baseSearchDto.UserDelivery.Value switch
                {
                    0 => query.Where(s => s.IsPaid && s.UserReceived == null && s.ProductOrderStatus.Label == sendLabel && s.ProductOrderState.Label != canceledLabel),
                    1 => query.Where(s => s.UserReceived == true),
                    2 => query.Where(s => s.UserReceived == false),
                    _ => query
                };
            }
            if (!string.IsNullOrEmpty(baseSearchDto.Q))
            {
                var queryText = baseSearchDto.Q.Trim();
                query = query.Where(s => s.OrderCode == queryText || s.Id == queryText ||
                    s.User.FirstName.Contains(queryText) || s.User.LastName.Contains(queryText) || s.User.Mobile.Contains(queryText));
            }
            if (!string.IsNullOrEmpty(baseSearchDto.TrackingCode))
            {
                query = query.Where(s => s.TrackingCode.Contains(baseSearchDto.TrackingCode));
            }
            if (baseSearchDto.DateFrom.HasValue)
            {
                query = query.Where(s => s.CreateDate >= baseSearchDto.DateFrom);
            }
            if (baseSearchDto.DateTo.HasValue)
            {
                query = query.Where(s => s.CreateDate <= baseSearchDto.DateTo);
            }
            if (baseSearchDto.HasCancelRequestDate.HasValue)
            {
                query = query.Where(s => s.CancelRequestDate.HasValue == baseSearchDto.HasCancelRequestDate);
            }
            if (baseSearchDto.HasReserveDate.HasValue)
            {
                query = query.Where(s => s.ReserveDate.HasValue == baseSearchDto.HasReserveDate);
            }
            if (baseSearchDto.HasParentOrderId.HasValue)
            {
                query = query.Where(s => (!string.IsNullOrEmpty(s.ParentOrderId)) == baseSearchDto.HasParentOrderId);
            }
            if (baseSearchDto.HasChildOrderId.HasValue)
            {
                query = query.Where(s => (!string.IsNullOrEmpty(s.ChildOrderId)) == baseSearchDto.HasChildOrderId);
            }
            switch (baseSearchDto.SortBy)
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
                case Common.Enumerable.SortEnum.Expensive:
                    {
                        query = query.OrderByDescending(s => s.Price);
                        break;
                    }
                case Common.Enumerable.SortEnum.Inexpensive:
                    {
                        query = query.OrderBy(s => s.Price);
                        break;
                    }
                default:
                    break;
            }

            var result = new ProductOrderSearchDto(baseSearchDto, query, mapper);
            foreach (var order in result.List)
                if (order.ProductOrderStores != null)
                    foreach (var store in order.ProductOrderStores)
                        if (!customerDeliveryCodes || !baseSearchDto.UserId.HasValue || store.ShipmentStatus != ShipmentStatusEnum.PickedUp ||
                            store.ShippingProvider != ShippingProviderEnum.Miare || order.UserReceived != null)
                            store.ShipmentDeliveryCode = null;
            return result;
        }

        public async Task<BaseResultDto> ProductPaymentCallback(string productOrderId, bool fromWallet = false)
        {
            var productOrder = await _context.ProductOrders.AsTracking().Include(s => s.User).Include(s => s.Address).ThenInclude(s => s.City).Include(s => s.Rebate).Include(s => s.ProductOrderStores).ThenInclude(s => s.Store).Include(s => s.ProductOrderStores).ThenInclude(s => s.ProductOrderItems).ThenInclude(s => s.ProductItem).ThenInclude(s => s.Product).FirstOrDefaultAsync(s => s.Id == productOrderId);
            if (productOrder == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (productOrder.IsPaid)
                return new BaseResultDto(true);

            await UpdateProductOrderCommissionDto(productOrder);
            var clubAmounts = Application.Services.PastilClubSrvs.LoyaltySrv.ClubPaymentAmounts.Product(productOrder);
            await _clubPointIntegrationService.CapturePaymentAsync(productOrder.UserId,
                Entities.Entities.PastilClubField.ClubPointSourceTypeEnum.ProductOrder, productOrder.Id,
                clubAmounts.Gross, clubAmounts.Commission, clubAmounts.Discount, clubAmounts.Paid,
                commissionSnapshotJson: Application.Services.PastilClubSrvs.LoyaltySrv.ClubPaymentAmounts.ProductCommissionSnapshot(productOrder));

            if (productOrder.ClubFreeDeliveryBenefitId.HasValue && productOrder.ClubDeliveryDiscount > 0)
            {
                var now = DateTimeOffset.UtcNow;
                var benefit = await _context.ClubFreeDeliveryBenefits.AsTracking()
                    .Include(item => item.RewardRedemption)
                        .ThenInclude(item => item.RewardTemplate)
                    .FirstOrDefaultAsync(item =>
                        item.Id == productOrder.ClubFreeDeliveryBenefitId.Value &&
                        item.UserId == productOrder.UserId &&
                        item.RemainingUsageCount > 0 &&
                        item.ExpiresAt > now);
                if (benefit == null)
                    return new BaseResultDto(false, "CLUB_FREE_DELIVERY_NOT_AVAILABLE");

                benefit.RemainingUsageCount--;
                _context.ClubRewardCostTransactions.Add(new Entities.Entities.PastilClubField.ClubRewardCostTransaction
                {
                    RewardRedemptionId = benefit.RewardRedemptionId,
                    UserId = productOrder.UserId,
                    BusinessType = Entities.Entities.PastilClubField.ClubRewardTargetTypeEnum.Store,
                    BusinessId = benefit.StoreId,
                    RewardType = Entities.Entities.PastilClubField.ClubRewardTypeEnum.FreeDelivery,
                    GrossValue = Convert.ToDecimal(productOrder.ClubDeliveryDiscount),
                    PastilFundedValue = Convert.ToDecimal(productOrder.ClubDeliveryDiscount),
                    OrderId = productOrder.Id,
                    CreateDate = DateTime.UtcNow
                });
            }

            if (fromWallet && productOrder.WalletPrice > 0)
            {
                var walletItem = new WalletDto() { Painding = false, Amount = productOrder.WalletPrice, UserId = productOrder.UserId, ProductOrderId = productOrder.Id };
                var walletResult = await _walletService.InsertUpdateProductOrderAsync(walletItem, true);
                if (!walletResult.IsSuccess)
                    return new BaseResultDto(false);
            }
            if (productOrder.Rebate != null)
            {
                _rebateService.IncreaseUseCount(productOrder);
            }
            await _shipmentService.StagePaidTipaxShipmentsAsync(productOrder);
            productOrder.IsPaid = true;
            await UpdateProductOrderCommissionDto(productOrder);
            double scoreRatio = 10000;
            double earnedScore = Math.Floor(productOrder.PaymentPrice / scoreRatio);

            if (earnedScore > 0)
            {
                await _scoreService.AddScoreAsync(
                    userId: productOrder.UserId,
                    amount: earnedScore,
                    type: ScoreTransactionType.ScoreTransactionType_ProductOrder,
                    referenceId: productOrder.Id.ToString()
                );
            }
            await _context.SaveChangesAsync();
            try
            {
                await _shipmentService.CreateForPaidOrderAsync(productOrder);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Post-payment shipment creation failed for order {OrderId}.", productOrder.Id);
            }
            var cart = await _context.Carts.AsTracking().Include(s => s.CartStores.Where(a => a.Active)).ThenInclude(s => s.CartItems).FirstOrDefaultAsync(s => s.UserId == productOrder.UserId);
            if (cart != null)
            {
                cart.DeliveryId = null;
                foreach (var item in cart.CartStores.ToList())
                {
                    _context.CartItems.RemoveRange(item.CartItems);
                    _context.CartStores.Remove(item);
                }
                await _context.SaveChangesAsync();
            }
            await _userProductService.InsertOrderItemAsyncDto(productOrder);
            await _productService.IncreaseSellCountAsync(productOrder);
            string nameText = string.Format("{0}_{1}", productOrder.User.FirstName, productOrder.User.LastName).Replace(" ", "_");

            string bonusCode = productOrder.ReferralCode;

            if (!string.IsNullOrEmpty(bonusCode))
            {
                await AddBonusAmountToWalletAsync(productOrder);
            }
            var notification = new ProductOrderRegisteredNotification
            {
                UserId = productOrder.UserId,
                UserFullName = $"{productOrder.User.FirstName} {productOrder.User.LastName}".Trim(),
                UserMobile = productOrder.User.Mobile,
                OrderId = productOrder.Id,
                OrderCode = productOrder.OrderCode,
                NameToken = nameText,
                StoreNamesText = RegisterOrderStoreNames(productOrder),
                StoreIds = productOrder.ProductOrderStores.Select(store => store.StoreId).Distinct().ToList(),
                // Scheduled Miare shipments send their own order confirmation SMS.
                StoreMobiles = productOrder.ProductOrderStores
                    .Where(store => store.ShippingProvider != ShippingProviderEnum.Miare
                        || store.ShippingIsExpress || !store.ShippingSlotId.HasValue || !store.ShippingSlotDate.HasValue)
                    .Select(productOrderStore => productOrderStore.Store?.Mobile?.Trim())
                    .Where(mobile => !string.IsNullOrEmpty(mobile))
                    .Distinct()
                    .ToList()
            };
            if (_context.CurrentTransaction != null)
                _postCommit.Add("ProductOrderRegistered", sp => sp.GetRequiredService<IProductOrderRegisteredNotifier>().NotifyAsync(notification));
            else
                await _registeredNotifier.NotifyAsync(notification);
            return new BaseResultDto(true);
        }

        private static string RegisterOrderStoreNames(ProductOrder productOrder)
        {
            var names = productOrder.ProductOrderStores
                .Select(productOrderStore => productOrderStore.Store?.Name?.Trim())
                .Where(name => !string.IsNullOrEmpty(name))
                .Distinct();
            return string.Join("، ", names);
        }

        public Task UpdateProductOrderCommissionDto(ProductOrder order)
        {
            if (order == null || (order.SiteFundedDiscount.HasValue && order.ProviderFundedDiscount.HasValue) || order.StoreShare > 0 || order.SiteShare > 0)
                return Task.CompletedTask;

            var shares = ProductOrderCommissionRules.ForOrder(order);
            order.PastilFundedAmount = (double)Math.Round(shares.PastilProductDiscount, 2);
            order.StoreShare = (double)shares.Store;
            order.SiteFundedDiscount = (double)shares.PastilFunded;
            order.ProviderFundedDiscount = (double)shares.ProviderFunded;
            order.RebateSiteFundedPercent = shares.CouponSitePercent;
            foreach (var store in order.ProductOrderStores.Where(s => !s.Deleted))
                store.CommissionPercent ??= store.Store.CommissionPercent;
            order.SiteShare = (double)(shares.SitePure + shares.Delivery);

            return Task.CompletedTask;
        }
        public async Task<BaseResultDto> ChangeStatusAsync(ProductOrderDto dto, bool allowMiareOverride = false)
        {
            var item = await _context.ProductOrders.AsTracking().Include(s => s.User).FirstOrDefaultAsync(s => s.Id == dto.Id);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            var statusLabels = Enum.GetNames(typeof(ProductOrderStatusEnum));
            if (!await _context.Codes.AnyAsync(c => c.Id == dto.ProductOrderStatusId && statusLabels.Contains(c.Label)))
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            var deliveredId = await _codeService.GetIdByLabelAsync(ProductOrderStatusEnum.ProductOrderStatus_Delivered.ToString());
            if (dto.ProductOrderStatusId == deliveredId && item.ProductOrderStatusId != deliveredId)
                return new BaseResultDto(false, Resource.Notification.ProductOrderDeliveredOnlyByUser);
            if (!ProductOrderDeliveryRules.StaffMayChangeStatus(item.ProductOrderStatusId, dto.ProductOrderStatusId, deliveredId, item.UserReceived))
                return new BaseResultDto(false, Resource.Notification.ProductOrderStatusLockedByUserConfirmation);

            var sendStatusId = await _codeService.GetIdByLabelAsync(ProductOrderStatusEnum.ProductOrderStatus_Send.ToString());
            if (dto.ProductOrderStatusId == sendStatusId && item.ProductOrderStatusId != sendStatusId &&
                await _context.ProductOrderStores.AnyAsync(os => os.ProductOrderId == item.Id && !os.Deleted &&
                    os.ShippingProvider == ShippingProviderEnum.Tipax && (os.Shipment == null ||
                    (os.Shipment.Status != ShipmentStatusEnum.PickedUp && os.Shipment.Status != ShipmentStatusEnum.Delivered))))
                return new BaseResultDto(false, "ارسال سفارش پس از جمع‌آوری مرسوله توسط تیپاکس ثبت می‌شود.");
            if (!allowMiareOverride && dto.ProductOrderStatusId == sendStatusId && item.ProductOrderStatusId != sendStatusId &&
                await _context.ProductOrderStores.AnyAsync(os => os.ProductOrderId == item.Id && !os.Deleted && os.ShippingProvider == ShippingProviderEnum.Miare))
                return new BaseResultDto(false, Resource.Notification.ShipmentMiareManualShipBlocked);

            var previousStatusId = item.ProductOrderStatusId;
            item.ProductOrderStatus = null;
            item.ProductOrderStatusId = dto.ProductOrderStatusId;
            var statusProccess = await _codeService.GetIdByLabelAsync(ProductOrderStatusEnum.ProductOrderStatus_Proccess.ToString());
            var statusSend = await _codeService.GetIdByLabelAsync(ProductOrderStatusEnum.ProductOrderStatus_Send.ToString());
            var statusDelivered = await _codeService.GetIdByLabelAsync(ProductOrderStatusEnum.ProductOrderStatus_Delivered.ToString());
            var canceledState = await _codeService.GetIdByLabelAsync(ProductOrderStateEnum.ProductOrderState_Canceled.ToString());
            if (dto.ProductOrderStatusId == statusSend)
            {
                if (previousStatusId != statusSend || item.SentDate == null)
                    item.SentDate = DateTime.Now;
            }
            else
                item.SentDate = null;
            if (dto.ProductOrderStatusId == statusProccess)
            {
                item.ProcessingDate ??= DateTime.Now;
                await _pushNotificationService.SendPushAsync(pushType: PushTypeEnum.PushProccessOrderUser, userId: item.UserId, token1: item.User.FirstName, token2: item.Id);
            }
            _context.ProductOrders.Update(item);
            await _context.SaveChangesAsync();

            if (dto.ProductOrderStatusId == statusDelivered &&
                item.ProductOrderStateId != canceledState &&
                item.IsPaid)
                await _clubPointIntegrationService.ProductOrderCompletedAsync(item.UserId, item.Id);

            var dedicatedShippedSms = dto.ProductOrderStatusId == statusSend && previousStatusId != statusSend
                && await TrySendPostShippedAsync(item.Id);
            if (!dedicatedShippedSms && previousStatusId != statusSend && dto.ProductOrderStatusId == statusSend)
            await _messageSenderService.SendMessageAsync(messageType: MessageTypeEnum.ProductOrderChangeStatus, mobileReceptor: item.User.Mobile, emailReceptor: null, token1: item.User.FirstName, token2: item.OrderCode);
            return new BaseResultDto(true);
        }
        public async Task<BaseResultDto> ConfirmDeliveryAsync(string orderId, long userId, bool received, string note, bool onlyIfUnanswered = false)
        {
            try
            {
                note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
                if (note != null && note.Length > 500)
                    note = note.Substring(0, 500);

                var canceledLabel = ProductOrderStateEnum.ProductOrderState_Canceled.ToString();
                var sendLabel = ProductOrderStatusEnum.ProductOrderStatus_Send.ToString();
                var order = await _context.ProductOrders.AsNoTracking()
                    .Where(o => o.Id == orderId && o.UserId == userId && !o.Deleted)
                    .Select(o => new
                    {
                        o.IsPaid,
                        o.UserReceived,
                        ReceiptAsked = o.ReceiptAskedAtUtc != null,
                        o.UserReceivedAuto,
                        o.ProductOrderStatusId,
                        StatusLabel = o.ProductOrderStatus.Label,
                        StateLabel = o.ProductOrderState.Label
                    })
                    .FirstOrDefaultAsync();
                if (order == null)
                    return new BaseResultDto(false, Resource.Notification.NothingFound);
                if (onlyIfUnanswered && (!order.ReceiptAsked || order.UserReceived.HasValue && !order.UserReceivedAuto))
                    return new BaseResultDto(false, Resource.Notification.ProductOrderDeliveryNotAllowed);
                if (order.UserReceived == true && order.UserReceivedAuto && order.ReceiptAsked &&
                    order.IsPaid && order.StateLabel != canceledLabel)
                {
                    if (!received)
                        return await DisputeCourierDeliveryAsync(orderId, userId, note, onlyAutomatic: true);
                    var confirmed = await _context.ProductOrders.Where(o => o.Id == orderId && o.UserId == userId &&
                        o.UserReceived == true && o.UserReceivedAuto && o.ProductOrderStatusId == order.ProductOrderStatusId)
                        .ExecuteUpdateAsync(set => set.SetProperty(o => o.UserReceivedAuto, false));
                    return new BaseResultDto(confirmed == 1, confirmed == 1 ? Resource.Notification.Success : Resource.Notification.ProductOrderDeliveryNotAllowed);
                }
                if (!received && order.UserReceived == true &&
                    order.StatusLabel == ProductOrderStatusEnum.ProductOrderStatus_Delivered.ToString() &&
                    order.StateLabel != canceledLabel)
                {
                    var deliveredAt = await _context.Shipments.AsNoTracking()
                        .Where(sh => sh.ProductOrderStore.ProductOrderId == orderId && sh.Provider == ShippingProviderEnum.Miare && sh.Status == ShipmentStatusEnum.Delivered)
                        .OrderByDescending(sh => sh.DeliveredAtUtc)
                        .Select(sh => sh.DeliveredAtUtc)
                        .FirstOrDefaultAsync();
                    if (Application.Services.Order.ShippingSrv.ShipmentLifecycleRules.InDisputeWindow(deliveredAt, DateTime.UtcNow))
                        return await DisputeCourierDeliveryAsync(orderId, userId, note);
                }
                switch (ProductOrderDeliveryRules.Decide(order.IsPaid, order.StatusLabel, order.StateLabel, order.UserReceived, order.ReceiptAsked))
                {
                    case ProductOrderDeliveryRules.Decision.AlreadyConfirmed:
                        return new BaseResultDto(false, Resource.Notification.ProductOrderDeliveryAlreadyConfirmed);
                    case ProductOrderDeliveryRules.Decision.NotAllowed:
                        return new BaseResultDto(false, Resource.Notification.ProductOrderDeliveryNotAllowed);
                }

                var now = DateTime.Now;
                int affected;
                if (received)
                {
                    var deliveredId = await _codeService.GetIdByLabelAsync(ProductOrderStatusEnum.ProductOrderStatus_Delivered.ToString());
                    affected = await _context.ProductOrders
                        .Where(o => o.Id == orderId && o.UserId == userId && o.UserReceived != true &&
                            (!onlyIfUnanswered || o.UserReceived == null) && o.ProductOrderStatusId == order.ProductOrderStatusId)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(o => o.UserReceived, (bool?)true)
                            .SetProperty(o => o.UserReceivedDate, (DateTime?)now)
                            .SetProperty(o => o.UserReceiveNote, (string)null)
                            .SetProperty(o => o.ProductOrderStatusId, deliveredId));
                    if (affected == 0)
                        return new BaseResultDto(false, Resource.Notification.ProductOrderDeliveryNotAllowed);

                    await NotifyOrderReceivedAsync(orderId);
                    try { await _clubPointIntegrationService.ProductOrderCompletedAsync(userId, orderId); }
                    catch {   }
                }
                else
                {
                    affected = await _context.ProductOrders
                        .Where(o => o.Id == orderId && o.UserId == userId && o.UserReceived != true &&
                            (!onlyIfUnanswered || o.UserReceived == null) && o.ProductOrderStatusId == order.ProductOrderStatusId)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(o => o.UserReceived, (bool?)false)
                            .SetProperty(o => o.UserReceivedDate, (DateTime?)now)
                            .SetProperty(o => o.UserReceiveNote, note));
                    if (affected == 0)
                        return new BaseResultDto(false, Resource.Notification.ProductOrderDeliveryNotAllowed);
                    await NotifyStoresNotReceivedAsync(orderId);
                    if (order.UserReceived != false)
                        await NotifyAdminsNotReceivedAsync(orderId);
                }
                return new BaseResultDto(true, Resource.Notification.Success);
            }
            catch (Exception ex)
            {
                return new BaseResultDto(false, ExceptionResultHelper.ToClientMessage(ex));
            }
        }

        private async Task NotifyStoresNotReceivedAsync(string orderId)
        {
            try
            {
                var info = await _context.ProductOrders.AsNoTracking()
                    .Where(o => o.Id == orderId)
                    .Select(o => new
                    {
                        o.OrderCode,
                        CustomerName = (o.User.FirstName + " " + o.User.LastName).Trim(),
                        StoreIds = o.ProductOrderStores.Where(s => !s.Deleted).Select(s => s.StoreId).ToList()
                    })
                    .FirstOrDefaultAsync();
                if (info == null || info.StoreIds.Count == 0)
                    return;

                var recipients = await _context.Stores.AsNoTracking()
                    .Where(s => info.StoreIds.Contains(s.Id))
                    .SelectMany(s => s.Users)
                    .Select(u => u.Id)
                    .Distinct()
                    .ToListAsync();

                var key = ProductOrderDeliveryRules.NotReceivedKey(orderId);
                var typeId = (long)PushTypeEnum.PushProductOrderNotReceivedStore;
                foreach (var userId in recipients)
                {
                    try
                    {
                        var already = await _context.PushNotifications.AsNoTracking()
                            .AnyAsync(n => n.UserId == userId && n.Token2 == key && n.PushPattern.PushTypeId == typeId);
                        if (already)
                            continue;
                        await _pushNotificationService.SendPushAsync(PushTypeEnum.PushProductOrderNotReceivedStore, userId,
                            token1: info.CustomerName, token2: key, token3: info.OrderCode);
                    }
                    catch {   }
                }
            }
            catch {   }
        }

        public async Task<int> AutoConfirmDeliveriesAsync()
        {
            var nowUtc = DateTime.UtcNow;
            var now = nowUtc.ToLocalTime();
            var sendId = await _codeService.GetIdByLabelAsync(ProductOrderStatusEnum.ProductOrderStatus_Send.ToString());
            var deliveredId = await _codeService.GetIdByLabelAsync(ProductOrderStatusEnum.ProductOrderStatus_Delivered.ToString());
            var canceledId = await _codeService.GetIdByLabelAsync(ProductOrderStateEnum.ProductOrderState_Canceled.ToString());

            await _context.ProductOrders
                .Where(o => !o.Deleted && o.ProductOrderStatusId == sendId && o.SentDate == null)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.SentDate, (DateTime?)now));

            var dueBefore = now.AddHours(-ProductOrderDeliveryRules.AutoConfirmAfterHours);
            var dueBeforeUtc = nowUtc.AddHours(-ProductOrderDeliveryRules.AutoConfirmAfterHours);
            var warnBefore = now.AddHours(-ProductOrderDeliveryRules.WarnAfterHours);
            var warnBeforeUtc = nowUtc.AddHours(-ProductOrderDeliveryRules.WarnAfterHours);
            var awaitingResponse = _context.ProductOrders.Where(order =>
                !order.Deleted && order.IsPaid && order.UserReceived == null && order.ProductOrderStatusId == sendId &&
                order.ProductOrderStateId != canceledId && order.CancelledDate == null && order.SentDate != null &&
                (order.ReceiptAskedAtUtc != null || !order.ProductOrderStores.Any(store => !store.Deleted &&
                    store.Shipment != null && store.Shipment.Provider == ShippingProviderEnum.Miare) ||
                    order.ProductOrderStores.Any(store => !store.Deleted && store.Shipment == null)));
            var windows = awaitingResponse.Select(ProductOrderDeliveryRules.SelectConfirmationWindow)
                .Where(window => !window.CarrierDeliveryPending);
            var warningType = (long)PushTypeEnum.PushProductOrderAutoDeliveryWarning;
            var toWarn = await windows
                .Where(window => window.SentDate <= warnBefore &&
                    (window.CarrierDeliveredAtUtc == null || window.CarrierDeliveredAtUtc <= warnBeforeUtc) &&
                    (window.SentDate > dueBefore || window.CarrierDeliveredAtUtc > dueBeforeUtc) &&
                    !_context.PushNotifications.Any(n => n.UserId == window.UserId &&
                        n.Token2 == ProductOrderDeliveryRules.WarnKeyPrefix + window.OrderId &&
                        n.PushPattern.PushTypeId == warningType))
                .OrderBy(window => window.SentDate)
                .Take(200)
                .ToListAsync();
            foreach (var order in toWarn)
            {
                try
                {
                    var key = ProductOrderDeliveryRules.WarnKey(order.OrderId);
                    var calendar = new System.Globalization.PersianCalendar();
                    var deadline = order.Deadline.Value;
                    var at = deadline.Kind == DateTimeKind.Utc ? deadline.ToLocalTime() : deadline;
                    var atText = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                        $"{calendar.GetYear(at)}/{calendar.GetMonth(at):D2}/{calendar.GetDayOfMonth(at):D2} ساعت {at:HH:mm}");
                    await _pushNotificationService.SendPushAsync(PushTypeEnum.PushProductOrderAutoDeliveryWarning, order.UserId,
                        token1: null, token2: key, token3: order.OrderCode, token4: atText);
                }
                catch {   }
            }

            var dueWindows = windows.Where(window => window.SentDate <= dueBefore &&
                (window.CarrierDeliveredAtUtc == null || window.CarrierDeliveredAtUtc <= dueBeforeUtc));
            var due = await dueWindows.OrderBy(window => window.SentDate)
                .Select(window => new { window.OrderId, window.UserId, window.OrderCode })
                .Take(100)
                .ToListAsync();

            var confirmed = 0;
            foreach (var order in due)
            {
                try
                {
                    var affected = await awaitingResponse
                        .Where(o => o.Id == order.OrderId && dueWindows.Any(window => window.OrderId == o.Id))
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(o => o.UserReceived, (bool?)true)
                            .SetProperty(o => o.UserReceivedDate, (DateTime?)now)
                            .SetProperty(o => o.UserReceivedAuto, true)
                            .SetProperty(o => o.UserReceiveNote, (string)null)
                            .SetProperty(o => o.ProductOrderStatusId, deliveredId));
                    if (affected == 0)
                        continue;
                    confirmed++;

                    try { await _clubPointIntegrationService.ProductOrderCompletedAsync(order.UserId, order.OrderId); } catch { }
                    try
                    {
                        var key = ProductOrderDeliveryRules.AutoKey(order.OrderId);
                        await _pushNotificationService.SendPushAsync(PushTypeEnum.PushProductOrderAutoDelivered, order.UserId,
                            token1: null, token2: key, token3: order.OrderCode);
                    }
                    catch { }
                }
                catch {   }
            }
            return confirmed;
        }

        private static void StampCancellation(ProductOrder order, long? byStoreId)
        {
            if (order.CancelledDate.HasValue)
                return;
            order.CancelledDate = DateTime.Now;
            order.CancelledByActor = byStoreId.HasValue ? (int)OrderAdjustActor.Store : (int)OrderAdjustActor.Admin;
            order.CancelledStoreId = byStoreId;
        }

        public async Task<BaseResultDto> ChangeStateAsync(ProductOrderDto dto, long? byStoreId = null)
        {
            var item = await _context.ProductOrders.FirstOrDefaultAsync(s => s.Id == dto.Id);
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            var stateLabels = Enum.GetNames(typeof(ProductOrderStateEnum));
            if (!await _context.Codes.AnyAsync(c => c.Id == dto.ProductOrderStateId && stateLabels.Contains(c.Label)))
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            var canceledState = await _codeService.GetIdByLabelAsync(ProductOrderStateEnum.ProductOrderState_Canceled.ToString());
            var hasTipax = await _context.ProductOrderStores.AsNoTracking().AnyAsync(os =>
                os.ProductOrderId == item.Id && !os.Deleted && os.ShippingProvider == ShippingProviderEnum.Tipax);
            if (hasTipax && (item.CancelledDate != null || item.ProductOrderStateId == canceledState))
                return new BaseResultDto(false, "سفارش لغوشده تیپاکس قابل تغییر نیست.");
            if (dto.ProductOrderStateId == canceledState)
            {
                if (hasTipax)
                    return new BaseResultDto(false, "برای لغو سفارش تیپاکس و بازگشت وجه از عملیات «لغو سفارش» استفاده کنید.");
                StampCancellation(item, byStoreId);
            }

            item.ProductOrderState = null;
            item.ProductOrderStateId = dto.ProductOrderStateId;
            _context.ProductOrders.Update(item);
            await _context.SaveChangesAsync();

            if (dto.ProductOrderStateId == canceledState)
                await _clubPointIntegrationService.ProductOrderReversedAsync(item.UserId, item.Id);

            return new BaseResultDto(true);
        }
        public async Task<BaseResultDto> ChangeTrackingCode(ProductOrderDto order)
        {
            var productOrder = await _context.ProductOrders.Include(s => s.DeliveryType).Include(s => s.User).FirstOrDefaultAsync(s => s.Id == order.Id);
            if (productOrder != null)
            {
                if (await _context.ProductOrderStores.AnyAsync(s => s.ProductOrderId == order.Id && !s.Deleted && s.ShippingProvider == ShippingProviderEnum.Tipax) &&
                    !await _context.ProductOrderStores.AnyAsync(s => s.ProductOrderId == order.Id && !s.Deleted &&
                        s.ShippingProvider != ShippingProviderEnum.Tipax && s.ShippingProvider != ShippingProviderEnum.Miare))
                    return new BaseResultDto(false, "کد رهگیری مرسوله تیپاکس پس از تأیید شرکت حمل ثبت می‌شود.");
                productOrder.TrackingCode = order.TrackingCode;
                _context.ProductOrders.Update(productOrder);
                _context.SaveChanges();
                var sendId = await _codeService.GetIdByLabelAsync(ProductOrderStatusEnum.ProductOrderStatus_Send.ToString());
                if (!string.IsNullOrEmpty(productOrder.TrackingCode) && productOrder.ProductOrderStatusId == sendId)
                    await TrySendPostShippedAsync(productOrder.Id);
            }
            return new BaseResultDto(true);
        }
        public async Task<BaseResultDto> ChangeDescriptions(ProductOrderDto order)
        {
            var productOrder = await _context.ProductOrders.FindAsync(order.Id);
            if (productOrder != null)
            {
                productOrder.AdminDescription = order.AdminDescription;
                productOrder.UserDescription = order.UserDescription;
                _context.ProductOrders.Update(productOrder);
                _context.SaveChanges();

            }
            return new BaseResultDto(true);
        }
        public async Task UpdateWalletAsync(string productOrderId, bool complete)
        {
            await _walletService.InsertUpdateProductOrderAsync(new WalletDto { ProductOrderId = productOrderId }, complete: complete);
        }

        public async Task<BaseResultDto> AddBonusAmountToWalletAsync(ProductOrder productOrder)
        {
            var user = await _userService.GetUserByReferralCodeAsync(productOrder.ReferralCode);
            if (user == null)
            {
                return new BaseResultDto(false, Resource.Notification.UserWithTheProvidedBonusCodeNotFound);
            }

            var bonusReference = $"ReferralBonus:{productOrder.Id}";
            var existingWallet = await _context.Wallets.AsNoTracking()
                .FirstOrDefaultAsync(w => w.Name == bonusReference && w.UserId == user.Id && !w.Deleted);
            if (existingWallet != null)
            {
                return new BaseResultDto(true, Resource.Notification.BonusHasAlreadyBeenAddedToTheWalletForThisProductOrder);
            }

            var bonusAmount = productOrder.Price * _adminSettingHelperService.BaseAdminSetting.BonusPercent;
            int bonus = (int)bonusAmount;
            if (bonus <= 0)
                return new BaseResultDto(true);

            var wallet = new WalletDto
            {
                Name = bonusReference,
                Amount = bonus,
                IsIncrease = true,
                UserId = user.Id,
                Painding = false
            };

            var result = await _walletService.InsertAsyncDto(wallet);
            return new BaseResultDto(result.IsSuccess,
                result.IsSuccess ? Resource.Notification.BonusAmountAddedToWalletSuccessfully : Resource.Notification.Unsuccess);
        }
        public BaseResultDto<List<ProductOrderVDto>> GetReserved(long userId, long addressId)
        {
            var items = _context.ProductOrders.Where(s => s.UserId == userId && s.AddressId == addressId && string.IsNullOrEmpty(s.ChildOrderId) && s.ReserveDate.HasValue && s.ReserveDate.Value > DateTime.Now && s.ProductOrderState.Label == ProductOrderStateEnum.ProductOrderState_Normal.ToString() && s.ProductOrderStatus.Label == ProductOrderStatusEnum.ProductOrderStatus_Insert.ToString() && s.IsPaid);
            return new BaseResultDto<List<ProductOrderVDto>>(items.Any(), mapper.Map<List<ProductOrderVDto>>(items));
        }

        public async Task<BaseResultDto> SetCancelRequestAsync(ProductOrderDto productOrder)
        {
            var item = await _context.ProductOrders.FirstOrDefaultAsync(s => s.Id == productOrder.Id && s.UserId == productOrder.UserId);
            if (item != null)
            {
                if (item.IsPaid && item.CancelRequestDate == null)
                {
                    item.CancelRequestDate = DateTime.Now;
                    item.UserDescription = productOrder.UserDescription;
                    _context.ProductOrders.Update(item);
                    _context.SaveChanges();

                    return new BaseResultDto(true);
                }

            }
            return new BaseResultDto(false, val: Resource.Notification.InvalidData);

        }
        public async Task<BaseResultDto> AnswerCancelRequestAsync(ProductOrderDto productOrder)
        {
            var item = await _context.ProductOrders.AsNoTracking().Include(s => s.User).FirstOrDefaultAsync(s => s.Id == productOrder.Id);
            if (item != null)
            {
                var canceledState = await _codeService.GetIdByLabelAsync(ProductOrderStateEnum.ProductOrderState_Canceled.ToString());
                var hasTipax = item.IsPaid && await _context.ProductOrderStores.AsNoTracking().AnyAsync(os => os.ProductOrderId == item.Id &&
                    !os.Deleted && os.ShippingProvider == ShippingProviderEnum.Tipax);
                if (hasTipax)
                {
                    if (item.CancelledDate != null || item.ProductOrderStateId == canceledState)
                        return new BaseResultDto(false, "سفارش لغوشده تیپاکس قابل تغییر نیست.");
                    if (productOrder.ProductOrderStateId == canceledState)
                        return await _adjustments.CancelOrderAsync(item.Id, OrderAdjustActor.Admin, 0, productOrder.AdminDescription ?? item.UserDescription);
                    if (await _context.Shipments.AsNoTracking().AnyAsync(s => s.ProductOrderStore.ProductOrderId == item.Id &&
                        s.Provider == ShippingProviderEnum.Tipax && (s.Status == ShipmentStatusEnum.CancellationPending || s.Status == ShipmentStatusEnum.Cancelled)))
                        return new BaseResultDto(false, "لغو مرسوله تیپاکس شروع شده است. نتیجه لغو را پیگیری کنید.");
                    item.CancelRequestDate = null;
                }

                item.ProductOrderStateId = productOrder.ProductOrderStateId;
                item.AdminDescription = productOrder.AdminDescription;
                if (productOrder.ProductOrderStateId == canceledState)
                    StampCancellation(item, null);
                _context.ProductOrders.Update(item);
                await _context.SaveChangesAsync();

                if (productOrder.ProductOrderStateId == canceledState)
                {
                    await _clubPointIntegrationService.ProductOrderReversedAsync(item.UserId, item.Id);
                    await _shipmentService.CancelForOrderAsync(item.Id);
                }

                await _messageSenderService.SendMessageAsync(messageType: MessageTypeEnum.ProductOrderCancelAnswer, mobileReceptor: item.User.Mobile, emailReceptor: item.User.Email, token1: item.OrderCode);
                return new BaseResultDto(true);
            }
            return new BaseResultDto(false, val: Resource.Notification.InvalidData);

        }

        public async Task<BaseResultDto> UpdatePermittedAsyncDto(string id)
        {
            var item = await _context.ProductOrders.AsTracking().FirstOrDefaultAsync(s => s.Id == id);
            item.Permitted = true;
            _context.ProductOrders.Update(item);
            await _context.SaveChangesAsync();
            return new BaseResultDto(isSuccess: true, val: Resource.Notification.Success);
        }

        private async Task<bool> TrySendPostShippedAsync(string orderId)
        {
            try
            {
                var order = await _context.ProductOrders.AsNoTracking()
                    .Where(o => o.Id == orderId)
                    .Select(o => new { o.OrderCode, o.TrackingCode, o.PostShippedNotifiedAtUtc, o.User.FirstName, o.User.Mobile })
                    .FirstOrDefaultAsync();
                if (order == null || order.PostShippedNotifiedAtUtc != null || string.IsNullOrWhiteSpace(order.TrackingCode) || string.IsNullOrEmpty(order.Mobile))
                    return false;

                var storeNames = await _context.ProductOrderStores.AsNoTracking()
                    .Where(os => os.ProductOrderId == orderId && !os.Deleted &&
                        os.ShippingProvider != ShippingProviderEnum.Miare && os.ShippingProvider != ShippingProviderEnum.Tipax)
                    .Select(os => os.Store.Name)
                    .ToListAsync();
                if (storeNames.Count == 0)
                    return false;

                var now = DateTime.UtcNow;
                var claimed = await _context.ProductOrders
                    .Where(o => o.Id == orderId && o.PostShippedNotifiedAtUtc == null)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(o => o.PostShippedNotifiedAtUtc, (DateTime?)now));
                if (claimed == 0)
                    return false;

                await _messageSenderService.SendMessageAsync(
                    messageType: MessageTypeEnum.ProductOrderShippedPost,
                    mobileReceptor: order.Mobile,
                    emailReceptor: null,
                    token1: Application.Services.Order.CartSrv.AbandonedCartReminderRules.FirstNameOnly(order.FirstName) ?? Resource.Notification.AbandonedCartDefaultCustomerName,
                    token2: order.OrderCode,
                    token3: order.TrackingCode.Trim(),
                    token4: Application.Services.Order.ShippingSrv.ShipmentLifecycleRules.ForSmsToken(string.Join("،", storeNames.Distinct())));
                return true;
            }
            catch
            {
                return false;
            }
        }

        private async Task<BaseResultDto> DisputeCourierDeliveryAsync(string orderId, long userId, string note, bool onlyAutomatic = false)
        {
            var sendLabel = ProductOrderStatusEnum.ProductOrderStatus_Send.ToString();
            var deliveredLabel = ProductOrderStatusEnum.ProductOrderStatus_Delivered.ToString();
            var ids = await _context.Codes.AsNoTracking()
                .Where(c => c.Label == sendLabel || c.Label == deliveredLabel)
                .ToDictionaryAsync(c => c.Label, c => c.Id);
            var sendId = ids.GetValueOrDefault(sendLabel);
            var deliveredId = ids.GetValueOrDefault(deliveredLabel);
            var now = DateTime.Now;
            var affected = await _context.ProductOrders
                .Where(o => o.Id == orderId && o.UserId == userId && o.UserReceived == true && o.ProductOrderStatusId == deliveredId &&
                    (!onlyAutomatic || o.UserReceivedAuto))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.UserReceivedAuto, false)
                    .SetProperty(o => o.UserReceived, (bool?)false)
                    .SetProperty(o => o.UserReceivedDate, (DateTime?)now)
                    .SetProperty(o => o.UserReceiveNote, note)
                    .SetProperty(o => o.ProductOrderStatusId, sendId));
            if (affected == 0)
                return new BaseResultDto(false, Resource.Notification.ProductOrderDeliveryNotAllowed);

            try { await _clubPointIntegrationService.ProductOrderReversedAsync(userId, orderId); }
            catch {   }
            await NotifyStoresNotReceivedAsync(orderId);
            await NotifyAdminsNotReceivedAsync(orderId);
            try { await _shipmentService.ReportNotReceivedAsync(orderId); }
            catch {   }
            return new BaseResultDto(true, Resource.Notification.Success);
        }

        private sealed class OrderPartyInfo
        {
            public string OrderCode { get; init; }
            public List<long> StoreIds { get; init; }
        }

        private Task<OrderPartyInfo> LoadOrderPartyInfoAsync(string orderId) =>
            _context.ProductOrders.AsNoTracking()
                .Where(o => o.Id == orderId)
                .Select(o => new OrderPartyInfo
                {
                    OrderCode = o.OrderCode,
                    StoreIds = o.ProductOrderStores.Where(s => !s.Deleted).Select(s => s.StoreId).ToList()
                })
                .FirstOrDefaultAsync();

        private async Task PushToOrderStaffAsync(OrderPartyInfo info, PushTypeEnum storeType, PushTypeEnum adminType)
        {
            var storeIds = info.StoreIds;
            var storeUserIds = await _context.Stores.AsNoTracking()
                .Where(store => storeIds.Contains(store.Id))
                .SelectMany(store => store.Users)
                .Where(user => !user.Deleted && !user.Locked)
                .Select(user => user.Id)
                .Distinct()
                .ToListAsync();
            var adminUserIds = await _context.Users.AsNoTracking()
                .Where(user => SuperAdminIdentity.AdminRoleIds.Contains(user.RoleId) && !user.Deleted && !user.Locked)
                .Select(user => user.Id)
                .ToListAsync();
            foreach (var userId in storeUserIds)
                await SendStaffPushSafeAsync(storeType, userId, info.OrderCode);
            foreach (var userId in adminUserIds.Except(storeUserIds))
                await SendStaffPushSafeAsync(adminType, userId, info.OrderCode);
        }

        private async Task SendStaffPushSafeAsync(PushTypeEnum type, long userId, string orderCode)
        {
            try { await _pushNotificationService.SendPushAsync(type, userId, token1: orderCode); }
            catch {   }
        }

        private async Task NotifyOrderReceivedAsync(string orderId)
        {
            try
            {
                var info = await LoadOrderPartyInfoAsync(orderId);
                if (info == null || info.StoreIds.Count == 0)
                    return;
                await PushToOrderStaffAsync(info, PushTypeEnum.PushOrderReceivedStore, PushTypeEnum.PushOrderReceivedAdmin);
            }
            catch {   }
        }

        private async Task NotifyAdminsNotReceivedAsync(string orderId)
        {
            try
            {
                var info = await LoadOrderPartyInfoAsync(orderId);
                if (info == null)
                    return;
                var adminUserIds = await _context.Users.AsNoTracking()
                    .Where(user => SuperAdminIdentity.AdminRoleIds.Contains(user.RoleId) && !user.Deleted && !user.Locked)
                    .Select(user => user.Id)
                    .ToListAsync();
                foreach (var userId in adminUserIds)
                    await SendStaffPushSafeAsync(PushTypeEnum.PushShipmentNotReceivedAdmin, userId, info.OrderCode);
            }
            catch {   }
        }
    }
}
