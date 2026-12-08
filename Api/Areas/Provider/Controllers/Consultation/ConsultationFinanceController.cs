using Application.Common.Interface;
using Application.Common.Dto.Result;
using Application.Services.ProviderSrvs.ProviderFinanceSrv.Dto;
using Application.Services.ProviderSrvs.ProviderFinanceSrv.Iface;
using Application.Services.ProviderSrvs.ProviderSrv.Iface;
using Entities.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Api.Areas.Provider.Controllers
{
    [Area("Provider"), Route("api/[area]/[controller]"), ApiController, Authorize]
    public class ConsultationFinanceController : ControllerBase
    {
        private readonly IProviderFinanceService finance;
        private readonly IProviderService providers;
        private readonly ICurrentUserHelper currentUser;
        public ConsultationFinanceController(IProviderFinanceService finance, IProviderService providers, ICurrentUserHelper currentUser)
        { this.finance = finance; this.providers = providers; this.currentUser = currentUser; }
        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] ProviderTransactionInputDto input)
        {
            var providerId = await providers.GetProviderIdByUserAsync(currentUser.CurrentUser.UserId);
            if (!providerId.HasValue) return Ok(new BaseResultDto<ProviderTransactionSearchVDto>(false, Resource.Notification.AccessDenied, null));
            input ??= new ProviderTransactionInputDto();
            input.Kind = SettlementKindEnum.Consultation;
            return Ok(await finance.GetTransactionsAsync(providerId.Value, input));
        }
    }
}
