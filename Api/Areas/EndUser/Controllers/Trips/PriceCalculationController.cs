using Application.Common.Dto.Result;
using Application.Services.TripSrv.PriceCalculationSrv.Dto;
using Application.Services.TripSrv.PriceCalculationSrv.Iface;
using Application.Services.TripSrv.TripSrv.Dto;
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
        private readonly ILogger<PriceCalculationController> _logger;
        public PriceCalculationController(IPriceCalculationService priceCalculationService, ILogger<PriceCalculationController> logger)
        {
            _priceCalculationService = priceCalculationService;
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
