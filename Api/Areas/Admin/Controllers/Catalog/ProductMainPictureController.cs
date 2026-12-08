using Application.Services.ProductSrvs.ProductSrv.Iface;
using Application.Common.Dto.Result;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers
{
    /// <summary>
    /// تنظیم تصویر اصلی محصول (ایمپورت گروهی عکس محصولات در پنل).
    /// پیش‌فرض: فقط وقتی PictureId خالی است نوشته می‌شود و عکس موجود را عوض نمی‌کند.
    /// فقط با Replace=true (انتخاب صریح ادمین در پنل) عکس موجود جایگزین می‌شود؛ عکس قبلی از سرویس فایل پاک نمی‌شود.
    /// </summary>
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class ProductMainPictureController : ControllerBase
    {
        private readonly IProductMainPictureService _pictures;

        public ProductMainPictureController(IProductMainPictureService pictures)
        {
            _pictures = pictures;
        }

        public class SetMainPictureDto
        {
            public long ProductId { get; set; }
            public long PictureId { get; set; }

            /// <summary>true = اگر محصول از قبل تصویر اصلی دارد، جایگزینش شود (پیش‌فرض false)</summary>
            public bool Replace { get; set; }
        }

        public class SetMainPictureResultDto
        {
            /// <summary>true = تصویر اصلی ثبت (یا جایگزین) شد؛ false = محصول از قبل تصویر اصلی داشت و Replace نبود، پس دست‌نخورده ماند</summary>
            public bool Applied { get; set; }
        }

        /// <summary>
        /// ثبت تصویر اصلی (بدون Replace فقط اگر محصول تصویر اصلی ندارد)
        /// </summary>
        [HttpPut]
        [ProducesResponseType(typeof(BaseResultDto<SetMainPictureResultDto>), 200)]
        public async Task<IActionResult> Put([FromBody] SetMainPictureDto dto)
        {
            if (dto == null || dto.ProductId <= 0 || dto.PictureId <= 0)
                return Ok(new BaseResultDto<SetMainPictureResultDto>(false, Resource.Notification.InvalidData, null));

            var result = await _pictures.SetAsync(dto.ProductId, dto.PictureId, dto.Replace);
            var data = result.IsSuccess ? new SetMainPictureResultDto { Applied = result.Data } : null;
            return Ok(new BaseResultDto<SetMainPictureResultDto>(result.IsSuccess, result.Messages, data, result.Code));
        }
    }
}
