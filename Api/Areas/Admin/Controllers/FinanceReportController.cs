using Application.Common.Dto.Result;
using Application.Services.FinanceSrvs.FinanceReportSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;

namespace Api.Areas.Admin.Controllers
{
    /// <summary>
    /// گزارش مالی یکپارچه
    /// </summary>
    /// <remarks>همه‌ی پول پرداخت‌شده‌ی کاربران (درگاه + کیف پول) به تفکیک منبع، بازپرداخت‌ها، سهم سایت و شریک</remarks>
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class FinanceReportController : ControllerBase
    {
        private readonly IFinanceReportService _service;
        private readonly FinanceCompletedRevenueService _completedRevenue;

        public FinanceReportController(IFinanceReportService service, FinanceCompletedRevenueService completedRevenue)
        {
            _service = service;
            _completedRevenue = completedRevenue;
        }

        /// <summary>خلاصه‌ی مالی کل (اختیاری: بازه‌ی تاریخ)</summary>
        [HttpGet]
        [ProducesResponseType(typeof(BaseResultDto<FinanceReportRules.Summary>), 200)]
        public async Task<IActionResult> Get([FromQuery] FinanceReportInputDto dto)
            => Ok(await _service.GetAsync(dto));

        /// <summary>درآمد و تعداد خریدهای پرداخت‌شده و تکمیل‌شده در هشت بخش مستقل؛ تاریخ بر مبنای تکمیل است.</summary>
        [HttpGet("CompletedRevenue")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        [ProducesResponseType(typeof(BaseResultDto<CompletedRevenueSummaryDto>), 200)]
        public async Task<IActionResult> CompletedRevenue([FromQuery] FinanceReportInputDto dto, CancellationToken ct)
            => Ok(await _completedRevenue.GetAsync(dto, ct));

        [HttpGet("CompletedRevenueTrend")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        [ProducesResponseType(typeof(BaseResultDto<List<CompletedRevenueDayDto>>), 200)]
        public async Task<IActionResult> CompletedRevenueTrend([FromQuery] int days = 7, CancellationToken ct = default)
            => Ok(await _completedRevenue.GetTrendAsync(days, ct));
    }
}
