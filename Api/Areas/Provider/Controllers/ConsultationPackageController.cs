using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.ConsultationSrvs.ConsultationPackageSrv.Dto;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using Application.Services.ConsultationSrvs.ConsultationPackageSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Api.Areas.Provider.Controllers
{
    /// <summary>
    /// پکیج‌های نام‌دار «مشاوره آنلاین» (چت / تماس درون‌برنامه / تماس تصویری / تماس تلفنی) توسط مالک کلینیک — جدا از پکیج‌های عادی خدمات
    /// </summary>
    [Area("Provider")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class ConsultationPackageController : ControllerBase
    {
        private readonly IConsultationPackageService _service;
        private readonly ICurrentUserHelper _currentUserHelper;

        public ConsultationPackageController(IConsultationPackageService service, ICurrentUserHelper currentUserHelper)
        {
            _service = service;
            _currentUserHelper = currentUserHelper;
        }

        private long? ProviderId
        {
            get
            {
                var id = _currentUserHelper.CurrentUser.ProviderId;
                return id.HasValue && id.Value > 0 ? id : null;
            }
        }

        /// <summary>پکیج‌های مشاوره‌ی ارائه‌دهنده‌ی جاری</summary>
        [HttpGet]
        [ProducesResponseType(typeof(BaseResultDto<List<ConsultationPackageItemDto>>), 200)]
        public async Task<IActionResult> Get()
        {
            if (ProviderId is not { } providerId) return Forbid();
            return Ok(await _service.GetListAsync(ConsultationOwner.Provider(providerId)));
        }

        /// <summary>ساخت یک پکیج جدید (نام، کانال، مدت از فهرست ثابت، قیمت، توضیح و تصویر اختیاری)</summary>
        [HttpPost]
        [ProducesResponseType(typeof(BaseResultDto<ConsultationPackageItemDto>), 200)]
        public async Task<IActionResult> Post([FromBody] ConsultationPackageItemDto dto)
        {
            if (ProviderId is not { } providerId) return Forbid();
            return Ok(await _service.CreateAsync(ConsultationOwner.Provider(providerId), dto));
        }

        /// <summary>ویرایش یک پکیج (dto.id الزامی است؛ فعال/غیرفعال کردن هم با همین)</summary>
        [HttpPut]
        [ProducesResponseType(typeof(BaseResultDto<ConsultationPackageItemDto>), 200)]
        public async Task<IActionResult> Put([FromBody] ConsultationPackageItemDto dto)
        {
            if (ProviderId is not { } providerId) return Forbid();
            return Ok(await _service.UpdateAsync(ConsultationOwner.Provider(providerId), dto));
        }

        /// <summary>حذف پکیج؛ خریدهای قبلی نام و قیمت خودشان را نگه داشته‌اند</summary>
        [HttpDelete]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Delete(long id)
        {
            if (ProviderId is not { } providerId)
                return Forbid();

            return Ok(await _service.DeleteAsync(ConsultationOwner.Provider(providerId), id));
        }
    }
}
