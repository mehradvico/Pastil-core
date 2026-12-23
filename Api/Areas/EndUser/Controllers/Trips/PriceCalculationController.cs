using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Services.TripSrv.PriceCalculationSrv.Dto;
using Application.Services.TripSrv.PriceCalculationSrv.Iface;
using Application.Services.TripSrv.TripSrv.Dto;
using Application.Services.TripSrv.TripSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using System;

namespace Api.Areas.EndUser.Controllers
{
    /// <summary>
    /// مدیریت  سفر ها
    /// </summary>
    ///
    [Area("EndUser")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class PriceCalculationController : ControllerBase
    {
        private readonly IPriceCalculationService _priceCalculationService;
        private readonly ITripService _tripService;
        private readonly ICurrentUserHelper _currentUser;
        private readonly ILogger<PriceCalculationController> _logger;
        public PriceCalculationController(IPriceCalculationService priceCalculationService, ITripService tripService,
            ICurrentUserHelper currentUser, ILogger<PriceCalculationController> logger)
        {
            _priceCalculationService = priceCalculationService;
            _tripService = tripService;
            _currentUser = currentUser;
            _logger = logger;
        }

        /// <summary>
        /// بررسی محدودهٔ پت‌رسان هنگام انتخاب مبدأ، مقصد یا مقصد دوم، بدون محاسبهٔ قیمت.
        /// ارسال یک نقطه کافی است. کد ۴۶۰۱ نشان‌دهندهٔ نقطهٔ خارج از شهر تهران است.
        /// </summary>
        [HttpPost("coverage")]
        [EnableRateLimiting("MapSearch")]
        [ProducesResponseType(typeof(BaseResultDto<bool>), 200)]
        public async Task<IActionResult> CheckCoverage(TripCoverageRequestDto request) =>
            Ok(await _priceCalculationService.CheckCoverageAsync(request));

        /// <summary>برآورد کرایه و انتظار سفر پت‌رسان برای رزرو همان کاربر.</summary>
        [HttpPost("venue/{venue}/{reserveId:long}")]
        [EnableRateLimiting("TripPrice")]
        [ProducesResponseType(typeof(BaseResultDto<VenuePetResanPriceVDto>), 200)]
        public async Task<IActionResult> PreviewVenue(string venue, long reserveId, VenuePetResanRequest request)
        {
            PaymentCallbackTypeEnum? type = venue.ToLowerInvariant() switch
            {
                "clinic" => PaymentCallbackTypeEnum.ClinicReserve,
                "groomer" => PaymentCallbackTypeEnum.GroomerReserve,
                "coach" => PaymentCallbackTypeEnum.CoachReserve,
                _ => null
            };
            if (!type.HasValue)
                return NotFound();

            var result = await _tripService.PreviewVenueTripAsync(type.Value, reserveId, _currentUser.CurrentUser.UserId, request);
            return Ok(result);
        }

        /// <summary>
        /// محاسبه قیمت سفر. کد ۴۶۰۱ یعنی یکی از نقاط خارج از شهر تهران است و ۴۶۰۲ یعنی مرز شهر در دسترس نیست.
        /// </summary>
        /// <returns></returns>
        [HttpPost]
        [EnableRateLimiting("TripPrice")]
        [ProducesResponseType(typeof(BaseResultDto<double>), 200)]
        public async Task<IActionResult> Post(TripDto dto)
        {
            try
            {
                return Ok(await _priceCalculationService.PreviewTripPriceAsync(dto));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "PriceCalculationController.Post: trip price calculation failed.");
                return Ok(new BaseResultDto<double>(false, Resource.Notification.TripPriceCalculationFailed, 0));
            }
        }


    }
}
