using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Common.Enumerable.Code;
using Application.Services.Accounting.DriverSrv.Dto;
using Application.Services.TripSrv.TripSrv.Dto;
using Application.Services.TripSrv.TripSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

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
    public class TripController : ControllerBase
    {
        private readonly ITripService _tripService;
        private readonly ICurrentUserHelper _currentUserHelper;
        public TripController(ITripService tripService, ICurrentUserHelper currentUserHelper)
        {
            _tripService = tripService;
            _currentUserHelper = currentUserHelper;
        }

        /// <summary>وضعیت ثبت سفر فوری و بازهٔ حرکت برنامه‌ریزی‌شدهٔ پت‌رسان به وقت تهران.</summary>
        [HttpGet("booking-hours")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        [ProducesResponseType(typeof(BaseResultDto<PetResanBookingHoursDto>), 200)]
        public IActionResult BookingHours() => Ok(new BaseResultDto<PetResanBookingHoursDto>(true, _tripService.GetBookingHours()));

        /// <summary>
        ///  جستجو
        /// </summary>
        /// <returns></returns> 
        [HttpGet()]
        [ProducesResponseType(typeof(TripSearchDto), 200)]
        public IActionResult Get([FromQuery] TripInputDto dto)
        {
            dto.PassengerId = _currentUserHelper.CurrentUser.UserId;
            var search = _tripService.Search(dto);
            foreach (var trip in search.List)
                LimitDriverContact(trip.Driver, trip.TripStatusId, trip.ProgressUpdateDate);
            return Ok(search);
        }


        /// <summary>
        ///  اطلاعات آیتم 
        /// </summary>
        /// <param name="id">شناسه سفر</param>
        /// <returns>
        /// </returns>
        [HttpGet("{id}")]
        [ProducesResponseType(typeof(BaseResultDto<TripDto>), 200)]
        public async Task<IActionResult> Get(long id)
        {
            var Trip = await _tripService.FindAsyncDto(id);
            if (Trip.IsSuccess && Trip.Data?.UserId != _currentUserHelper.CurrentUser.UserId)
                return Ok(new BaseResultDto<TripDto>(false, Resource.Notification.AccessDenied, default!));
            if (Trip.Data != null)
                LimitDriverContact(Trip.Data.Driver, Trip.Data.TripStatusId, Trip.Data.ProgressUpdateDate);
            return Ok(Trip);
        }

        private static void LimitDriverContact(DriverVDto driver, long status, DateTime? completed)
        {
            if (driver == null || status == (long)TripStatusEnum.TripStatus_Accepted ||
                status == (long)TripStatusEnum.TripStatus_Compeleted && completed > DateTime.Now.AddHours(-12)) return;
            driver.Phone = null;
            if (driver.Owner != null) driver.Owner.Mobile = null;
        }
    }
}
