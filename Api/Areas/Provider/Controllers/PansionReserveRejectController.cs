using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.PansionSrvs.PansionReserveSrv.Dto;
using Application.Services.ReservationCancellationSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Provider.Controllers
{
    /// <summary>
    /// ثبت درخواست لغو رزرو پرداخت‌شده پانسیون یا مهد توسط مرکز
    /// </summary>
    [Area("Provider")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class PansionReserveRejectController : ControllerBase
    {
        private readonly ReservationCancellationService _cancellations;
        private readonly ICurrentUserHelper _currentUser;

        public PansionReserveRejectController(ReservationCancellationService cancellations, ICurrentUserHelper currentUser)
        {
            _cancellations = cancellations;
            _currentUser = currentUser;
        }

        /// <summary>ثبت دلیل درخواست لغو برای مدیر</summary>
        [HttpPut]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Put(PansionReserveDecisionDto dto)
        {
            return Ok(await _cancellations.RequestAsync("pansion", dto.Id, _currentUser.CurrentUser.UserId, dto.Reason, HttpContext.RequestAborted));
        }
    }
}
