using Application.Common.Dto.Result;
using Application.Services.PansionSrvs.PansionReserveSrv.Dto;
using Application.Services.ReservationCancellationSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Pansion.Controllers
{
    /// <summary>
    /// مدیریت کنسلی رزرو نماینده
    /// </summary>
    /// 
    [Area("Provider")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class PansionReserveCancelController : ControllerBase
    {
        private readonly ReservationCancellationService _cancellations;
        private readonly Application.Common.Interface.ICurrentUserHelper _currentUser;
        public PansionReserveCancelController(ReservationCancellationService cancellations, Application.Common.Interface.ICurrentUserHelper currentUser)
        {
            _cancellations = cancellations;
            this._currentUser = currentUser;
        }

        /// <summary>
        ///  ویرایش آیتم 
        /// </summary>
        /// <returns>
        /// </returns>
        [HttpPut]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Put(PansionReserveCancelDto dto)
        {
            // نسخه‌های قبلی برنامه نیز درخواست لغو را برای بررسی مدیر ثبت می‌کنند.
            if (dto == null || !dto.IsCancel)
                return Ok(new BaseResultDto(false, Resource.Notification.AccessDenied));
            return Ok(await _cancellations.RequestAsync("pansion", dto.Id, _currentUser.CurrentUser.UserId, dto.CancelDetail, HttpContext.RequestAborted));
        }
    }
}
