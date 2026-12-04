using Application.Common.Dto.Result;
using Application.Services.ProviderSrvs.ProviderFinanceSrv.Dto;
using Application.Services.ProviderSrvs.ProviderFinanceSrv.Iface;
using Entities.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;

namespace Api.Areas.Admin.Controllers
{
    /// <summary>
    /// حسابداری ارائه‌دهندگان
    /// </summary>
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class ProviderFinanceController : ControllerBase
    {
        private readonly IProviderFinanceService _service;
        public ProviderFinanceController(IProviderFinanceService service)
        {
            _service = service;
        }

        /// <summary>
        /// لیست ارائه‌دهندگان با مانده‌ی تسویه‌نشده‌ی نمایندگی‌ها و فروشگاه‌ها
        /// </summary>
        [HttpGet]
        [ProducesResponseType(typeof(ProviderFinanceSearchVDto), 200)]
        public async Task<IActionResult> Get([FromQuery] ProviderFinanceInputDto dto)
        {
            return Ok(await _service.SearchAsync(dto));
        }

        /// <summary>
        /// جمع هر استخر، تفکیک هر نمایندگی/فروشگاه و کارت‌های بانکی یک ارائه‌دهنده
        /// </summary>
        [HttpGet("{providerId}")]
        [ProducesResponseType(typeof(BaseResultDto<ProviderFinanceDetailVDto>), 200)]
        public async Task<IActionResult> Get(long providerId)
        {
            return Ok(await _service.GetDetailAsync(providerId));
        }

        /// <summary>
        /// ریز ردیف‌های تسویه‌نشده‌ی یک استخر (kind: 1 نمایندگی‌ها، 2 فروشگاه‌ها) - پیش‌نمایش ثبت تسویه
        /// </summary>
        [HttpGet("{providerId}/pending")]
        [ProducesResponseType(typeof(BaseResultDto<ProviderPendingVDto>), 200)]
        public async Task<IActionResult> GetPending(long providerId, [FromQuery] SettlementKindEnum kind)
        {
            return Ok(await _service.GetPendingAsync(providerId, kind));
        }

        [HttpGet("venues/{kind}/{venueId:long:min(1)}/transactions")]
        [ProducesResponseType(typeof(BaseResultDto<ProviderTransactionSearchVDto>), 200)]
        public async Task<IActionResult> GetTransactions([FromRoute] SettlementKindEnum kind, [FromRoute] long venueId, [FromQuery] ProviderTransactionInputDto input)
        {
            if (!Enum.IsDefined(kind) || kind == SettlementKindEnum.Consultation)
                return BadRequest();
            input.VenueId = venueId;
            return Ok(await _service.GetVenueTransactionsAsync(kind, venueId, input));
        }

        /// <summary>ریز حساب ارائه‌دهنده با فیلتر بخش، مرکز، وضعیت تسویه و جستجوی کد یا مشتری.</summary>
        [HttpGet("{providerId}/transactions")]
        [ProducesResponseType(typeof(BaseResultDto<ProviderTransactionSearchVDto>), 200)]
        public async Task<IActionResult> GetTransactions(long providerId, [FromQuery] ProviderTransactionInputDto input)
        {
            if (input.Kind.HasValue && !Enum.IsDefined(typeof(SettlementKindEnum), input.Kind.Value))
                return BadRequest();
            if (input.VenueId.HasValue && !input.Kind.HasValue)
                return BadRequest();
            return Ok(await _service.GetTransactionsAsync(providerId, input));
        }
    }
}
