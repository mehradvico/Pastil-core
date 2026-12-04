using Application.Common.Dto.Result;
using Application.Services.ReservationCancellationSrv;
using Application.Common.Interface;
using Application.Services.GroomerSrvs.GroomerReserveSrv.Dto;
using Application.Services.GroomerSrvs.GroomerReserveSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Application.Services.ReserveCompleteSrv;
using Application.Services.VenueOperatorSrv;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Api.Areas.Provider.Controllers
{
    /// <summary>
    /// رزروهای آرایشگاه‌های من: لیست، تأیید/رد و تکمیل
    /// </summary>
    [Area("Provider")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class GroomerReserveController : ControllerBase
    {
        private readonly IGroomerReserveService _service;
        private readonly IGroomerReserveApprovalService _approval;
        private readonly ICurrentUserHelper _currentUser;
        private readonly ReservationCancellationService _cancellations;

        public GroomerReserveController(IGroomerReserveService service, IGroomerReserveApprovalService approval, ICurrentUserHelper currentUser, ReservationCancellationService cancellations)
        {
            _service = service;
            _approval = approval;
            _cancellations = cancellations;
            _currentUser = currentUser;
        }

        private long UserId => _currentUser.CurrentUser.UserId;

        /// <summary>فقط رزروهای پرداخت‌شده‌ی آرایشگاه‌های من</summary>
        [HttpGet]
        [ProducesResponseType(typeof(GroomerReservePage), 200)]
        public IActionResult Get([FromQuery] GroomerReserveSearchInputDto dto)
        {
            dto.OwnerUserId = UserId;
            dto.BookerId = null;
            dto.ProviderId = null;
            dto.OnlyPaid = true;
            return Ok(_service.Search(dto));
        }

        [HttpGet("{id:long}")]
        [ProducesResponseType(typeof(BaseResultDto<GroomerReserveVDto>), 200)]
        public async Task<IActionResult> Get(long id) => Ok(await _service.FindAsync(id, null, UserId));

        [HttpPut("Approve")]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Approve(long id) => Ok(await _approval.ApproveAsync(id, UserId));

        /// <summary>ثبت درخواست لغو با دلیل برای بررسی مدیر</summary>
        [HttpPut("Reject")]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Reject(GroomerReserveReasonDto dto) => Ok(await _cancellations.RequestAsync("groomer", dto.Id, UserId, dto.Reason, HttpContext.RequestAborted));

        /// <summary>پیشنهاد یک زمان آزاد به مشتری. زمان فعلی تا تأیید رزروکننده حفظ می‌شود.</summary>
        [HttpPut("Reschedule")]
        [ProducesResponseType(typeof(BaseResultDto<GroomerReserveVDto>), 200)]
        public async Task<IActionResult> Reschedule(GroomerReserveRescheduleDto dto) => Ok(await _service.RescheduleAsync(dto.Id, dto.NewDoDate, UserId));

        /// <summary>تکمیل رزرو بعد از انجام خدمت (مالک یا پرسنل انتخاب‌شده‌ی همین رزرو)</summary>
        /// <remarks>بدنه اختیاری است: finalAmount، receivedAtVenue، notReceived، detail. بدون بدنه = مبلغ نهایی همان قیمت و باقی‌مانده در محل دریافت شده.
        /// طراحی: backend/Docs/RESERVE_COMPLETE_FINAL_AMOUNT_NEMAYANDE_APP_FA.md</remarks>
        /// <summary>سپردن رزرو پرداخت‌شده به یکی از پرسنل (یا خود مالک)؛ assigneeUserId خالی = برداشتن پرسنل. پرسنل در پنل اپراتور می‌بیند و پوش می‌گیرد.</summary>
        [HttpPut("Assign")]
        [ProducesResponseType(typeof(BaseResultDto<GroomerReserveVDto>), 200)]
        public async Task<IActionResult> Assign(VenueReserveAssignDto dto) => Ok(await _service.AssignAsync(dto.Id, dto.AssigneeUserId, UserId));

        [HttpPut("Complete")]
        [ProducesResponseType(typeof(BaseResultDto<GroomerReserveVDto>), 200)]
        public async Task<IActionResult> Complete(long id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReserveCompleteDto dto = null)
            => Ok(await _service.CompleteAsync(id, UserId, dto));
    }
}
