using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.Order.ShippingSrv.Dto;
using Application.Services.Order.ShippingSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Areas.Seller.Controllers
{
    /// <summary>
    /// تأیید آماده‌سازی سفارش‌های ارسال با میاره توسط فروشنده
    /// </summary>
    [Area("Seller")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class ShipmentController : ControllerBase
    {
        private readonly IShipmentService _shipmentService;
        private readonly IShipmentTrackingService _trackingService;
        private readonly ICurrentUserHelper _currentUser;

        public ShipmentController(IShipmentService shipmentService, IShipmentTrackingService trackingService, ICurrentUserHelper currentUser)
        {
            _shipmentService = shipmentService;
            _trackingService = trackingService;
            _currentUser = currentUser;
        }

        private long StoreId => _currentUser.CurrentUser?.StoreId ?? 0;

        /// <summary>
        /// سفارش‌های منتظر تأیید فروشگاه و سفارش‌های پذیرفته‌شده در حال آماده‌سازی.
        /// </summary>
        [HttpGet("Awaiting")]
        [ProducesResponseType(typeof(BaseResultDto<List<SellerShipmentVDto>>), 200)]
        public async Task<IActionResult> GetAwaiting(CancellationToken cancellationToken)
        {
            if (StoreId <= 0)
                return Ok(new BaseResultDto(false, Resource.Notification.AccessDenied));
            return Ok(await _shipmentService.GetAwaitingForStoreAsync(StoreId, cancellationToken));
        }

        /// <summary>
        /// ردیابی پیک یک سفارش این فروشگاه: مراحل، نام/تلفن/موقعیت پیک (فقط وقتی پیک به‌سمت فروشگاه می‌آید) و فاصله تا فروشگاه.
        /// سفارش فروشگاه دیگر = «یافت نشد». اپ تا وقتی <c>isFinal</c> نشده هر <c>pollSeconds</c> ثانیه دوباره بخواند.
        /// </summary>
        [HttpGet("Tracking")]
        [ProducesResponseType(typeof(BaseResultDto<ShipmentTrackingVDto>), 200)]
        public async Task<IActionResult> GetTracking([FromQuery] long productOrderStoreId, CancellationToken cancellationToken)
        {
            if (StoreId <= 0)
                return Ok(new BaseResultDto(false, Resource.Notification.AccessDenied));
            return Ok(await _trackingService.GetForStoreAsync(StoreId, productOrderStoreId, cancellationToken));
        }

        /// <summary>
        /// پذیرش سفارش بازه‌ای برای درخواست خودکار پیک، یا تأیید و درخواست فوری پیک اکسپرس.
        /// </summary>
        [HttpPost("Confirm")]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Confirm(ShipmentConfirmDto dto, CancellationToken cancellationToken)
        {
            if (StoreId <= 0)
                return Ok(new BaseResultDto(false, Resource.Notification.AccessDenied));
            if (dto == null || dto.ProductOrderStoreId <= 0)
                return Ok(new BaseResultDto(false, Resource.Notification.InvalidData));
            return Ok(await _shipmentService.ConfirmBySellerAsync(StoreId, dto.ProductOrderStoreId, cancellationToken));
        }

        /// <summary>
        /// مسیر سازگار با نسخه‌های قدیمی اپ. همان رفتار Confirm را دارد.
        /// </summary>
        [HttpPost("Ready")]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Ready(ShipmentConfirmDto dto, CancellationToken cancellationToken)
        {
            if (StoreId <= 0)
                return Ok(new BaseResultDto(false, Resource.Notification.AccessDenied));
            if (dto == null || dto.ProductOrderStoreId <= 0)
                return Ok(new BaseResultDto(false, Resource.Notification.InvalidData));
            return Ok(await _shipmentService.MarkReadyBySellerAsync(StoreId, dto.ProductOrderStoreId, cancellationToken));
        }
    }
}
