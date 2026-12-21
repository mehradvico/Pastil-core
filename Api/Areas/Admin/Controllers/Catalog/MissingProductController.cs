using Api.Authorization;
using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.ProductSrvs.MissingProductSrv;
using Application.Services.ProductSrvs.MissingProductSrv.Dto;
using Application.Services.ProductSrvs.MissingProductSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers
{
    /// <summary>
    /// درخواست های کاتالوگ محصول
    /// </summary>
    /// <remarks>صف «درخواست افزودن به کاتالوگ» — بررسی محصولاتی که فروشنده‌ها در کاتالوگ پیدا نکرده‌اند</remarks>
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize(Policy = PolicyNames.AdminOnly)]
    public class MissingProductController : ControllerBase
    {
        private readonly IMissingProductService _service;
        private readonly MissingProductBulkReviewService _bulk;
        private readonly ICurrentUserHelper _currentUser;

        public MissingProductController(IMissingProductService service, MissingProductBulkReviewService bulk, ICurrentUserHelper currentUser)
        {
            _service = service;
            _bulk = bulk;
            _currentUser = currentUser;
        }

        /// <summary>فهرست درخواست‌ها. status خالی = همه به‌جز پیش‌نویس‌ها؛ status=submitted قدیمی‌ترین اول</summary>
        [HttpGet]
        [ProducesResponseType(typeof(BaseResultDto<MissingProductAdminListDto>), 200)]
        public async Task<IActionResult> Search([FromQuery] MissingProductAdminSearchDto dto, CancellationToken cancellationToken)
            => Ok(await _service.SearchAsync(dto, cancellationToken));

        /// <summary>جزئیات یک درخواست همراه «محصولات مشابه در کاتالوگ»</summary>
        [HttpGet("{id:long}")]
        [ProducesResponseType(typeof(BaseResultDto<MissingProductAdminDto>), 200)]
        public async Task<IActionResult> Get(long id)
            => Ok(await _service.GetAsync(id, HttpContext.RequestAborted));

        /// <summary>
        /// تأیید: محصول واقعی در کاتالوگ ساخته می‌شود و اگر فروشنده قیمت داده بود، ProductItem همان فروشگاه هم ساخته می‌شود
        /// </summary>
        [HttpPost("approve")]
        [ProducesResponseType(typeof(BaseResultDto<MissingProductApproveResultDto>), 200)]
        public async Task<IActionResult> Approve([FromBody] MissingProductApproveDto dto)
            => Ok(await _service.ApproveAsync(_currentUser.CurrentUser.UserId, dto));

        /// <summary>تأیید چند درخواست و ایجاد محصول در دسته‌بندی تعیین‌شده برای هر مورد</summary>
        [HttpPost("approve/batch")]
        [ProducesResponseType(typeof(BaseResultDto<List<MissingProductBulkReviewItemDto>>), 200)]
        public async Task<IActionResult> Approve([FromBody] MissingProductBulkApproveDto dto, CancellationToken cancellationToken)
            => Ok(await _bulk.ApproveAsync(_currentUser.CurrentUser.UserId, dto, cancellationToken));

        /// <summary>
        /// وصل به محصول موجود: محصول تکراری ساخته نمی‌شود؛ درخواست با همان ProductId تأیید می‌شود و در صورت قیمت، آیتم فروشگاه هم ساخته می‌شود
        /// </summary>
        [HttpPost("link")]
        [ProducesResponseType(typeof(BaseResultDto<MissingProductApproveResultDto>), 200)]
        public async Task<IActionResult> Link([FromBody] MissingProductLinkDto dto)
            => Ok(await _service.LinkAsync(_currentUser.CurrentUser.UserId, dto));

        /// <summary>رد با دلیل متنی (فروشنده می‌تواند اصلاح و دوباره بفرستد)</summary>
        [HttpPost("reject")]
        [ProducesResponseType(typeof(BaseResultDto<MissingProductAdminDto>), 200)]
        public async Task<IActionResult> Reject([FromBody] MissingProductRejectDto dto)
            => Ok(await _service.RejectAsync(_currentUser.CurrentUser.UserId, dto));

        /// <summary>رد چند درخواست با یک دلیل مشترک</summary>
        [HttpPost("reject/batch")]
        [ProducesResponseType(typeof(BaseResultDto<List<MissingProductBulkReviewItemDto>>), 200)]
        public async Task<IActionResult> Reject([FromBody] MissingProductBulkRejectDto dto, CancellationToken cancellationToken)
            => Ok(await _bulk.RejectAsync(_currentUser.CurrentUser.UserId, dto, cancellationToken));
    }
}
