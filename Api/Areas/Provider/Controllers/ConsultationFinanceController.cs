using Application.Common.Interface;
using Application.Common.Dto.Result;
using Application.Services.ProviderSrvs.ProviderFinanceSrv.Dto;
using Application.Services.ProviderSrvs.ProviderFinanceSrv.Iface;
using Entities.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
namespace Api.Areas.Provider.Controllers
{
    [Area("Provider"), Route("api/[area]/[controller]"), ApiController, Authorize]
    public class ConsultationFinanceController : ControllerBase
    {
        private readonly IProviderFinanceService finance;
        private readonly IDataBaseContext context;
        private readonly ICurrentUserHelper currentUser;
        public ConsultationFinanceController(IProviderFinanceService finance, IDataBaseContext context, ICurrentUserHelper currentUser)
        { this.finance = finance; this.context = context; this.currentUser = currentUser; }
        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] ProviderTransactionInputDto input)
        {
            var providerId = await context.Providers.AsNoTracking().Where(p => !p.Deleted && p.UserId == currentUser.CurrentUser.UserId)
                .Select(p => (long?)p.Id).FirstOrDefaultAsync();
            if (!providerId.HasValue) return Ok(new BaseResultDto<ProviderTransactionSearchVDto>(false, Resource.Notification.AccessDenied, null));
            input ??= new ProviderTransactionInputDto();
            input.Kind = SettlementKindEnum.Consultation;
            return Ok(await finance.GetTransactionsAsync(providerId.Value, input));
        }
    }
}
