using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.ReserveDebtSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.EndUser.Controllers
{
    [Area("EndUser"), Route("api/[area]/[controller]"), ApiController, Authorize]
    public class ReserveDebtController : ControllerBase
    {
        private readonly IReserveDebtService service;
        private readonly ICurrentUserHelper currentUser;
        public ReserveDebtController(IReserveDebtService service, ICurrentUserHelper currentUser)
        { this.service = service; this.currentUser = currentUser; }

        [HttpGet]
        public async Task<IActionResult> Get() => Ok(await service.GetMyDebtsAsync(currentUser.CurrentUser.UserId));

        [HttpPost("Pay")]
        public async Task<IActionResult> Pay([FromBody] ReserveDebtPayDto input)
        {
            if (input == null || input.ReserveId <= 0 || !Enum.IsDefined(typeof(ReserveDebtKindEnum), input.Kind))
                return Ok(new BaseResultDto(false, Resource.Notification.InvalidData));
            return Ok(await service.PayFromWalletAsync(currentUser.CurrentUser.UserId, input.ReserveId, (ReserveDebtKindEnum)input.Kind));
        }
    }
}
