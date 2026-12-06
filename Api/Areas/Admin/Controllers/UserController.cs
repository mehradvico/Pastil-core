using Application.Common.Dto.Result;
using Application.Common.Dto.Input;
using Application.Common.Interface;
using Application.Common.Security;
using Application.Services.Accounting.UserSrv.Iface;
using Application.Services.Accounting.RoleSrv.Iface;
using Application.Services.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace Api.Areas.Admin.Controllers
{
    /// <summary>
    /// کاربران
    /// </summary>
    ///
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class UserController : ControllerBase
    {

        private IUserService userService;
        private readonly ICurrentUserHelper _currentUser;
        private readonly IConfiguration _configuration;
        private readonly IRoleService _roles;
        public UserController(IUserService user, ICurrentUserHelper currentUser, IConfiguration configuration, IRoleService roles)
        {
            this.userService = user;
            _currentUser = currentUser;
            _configuration = configuration;
            _roles = roles;
        }

        private bool ActorIsSuperAdmin => _currentUser.CurrentUser?.IsSuperAdmin == true;

        private static BaseResultDto Denied() => new BaseResultDto(false, Resource.Notification.AccessDenied);

        /// <summary>
        ///  اطلاعات آیتم
        /// </summary>
        /// <param name="id">شناسه</param>
        /// <returns>
        /// </returns>
        [HttpGet("{id}")]
        [ProducesResponseType(typeof(BaseResultDto<UserDto>), 200)]
        public async Task<IActionResult> Get(long id)
        {
            var item = await userService.FindAsyncDto(id);
            return Ok(item);
        }
        /// <summary>
        ///  جستجو
        /// </summary>
        /// <returns></returns>
        [HttpGet]
        [ProducesResponseType(typeof(UserSearchDto), 200)]

        public IActionResult Get([FromQuery] UserInputDto search)
        {
            var list = userService.Search(search);
            return Ok(list);
        }

        /// <summary>
        /// نام نقش‌ها برای نمایش و فیلتر کاربران؛ تابع همان مجوز User/Get است.
        /// انتخاب نقش در فرم ساخت/ویرایش از مجوز همان عملیات User/Post یا User/Put پیروی می‌کند.
        /// </summary>
        [HttpGet("roles")]
        [ProducesResponseType(typeof(BaseSearchDto<RoleDto>), 200)]
        public IActionResult Get()
        {
            return Ok(_roles.Search(new BaseInputDto { PageSize = 1000 }));
        }
        /// <summary>
        /// آیتم جدید
        /// </summary>
        [HttpPost]
        [ProducesResponseType(typeof(BaseResultDto<UserDto>), 200)]

        public async Task<IActionResult> Post(UserDto userDto)
        {
            // مجوز User/Post شامل انتخاب نقش کاربر جدید است؛ محدودیت جداگانه‌ای بر اساس نوع ادمین ندارد.
            if (userDto == null || (!ActorIsSuperAdmin && SuperAdminIdentity.IsSuperAdminMobile(userDto.Mobile, _configuration)))
                return Ok(new BaseResultDto<UserDto>(false, Resource.Notification.AccessDenied, null));
            var dto = await userService.InsertAsyncDto(userDto);
            return Ok(dto);
        }
        /// <summary>
        /// ویرایش آیتم
        /// </summary>
        [HttpPut]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Put(UserDto userDto)
        {
            if (userDto == null)
                return Ok(Denied());

            var existing = (await userService.FindAsyncDto(userDto.Id))?.Data;
            if (existing != null)
            {
                var targetIsSuperAdmin = SuperAdminIdentity.IsSuperAdminMobile(existing.Mobile, _configuration);
                if (targetIsSuperAdmin)
                {
                    // حساب ادمین اصلی را هیچ ادمین دیگری ویرایش نمی‌کند؛ خودش هم از این مسیر نقش، شماره‌ی موبایل و قفل حسابش را
                    // نمی‌تواند عوض کند (شماره فقط با OTP از changeMobile، تا یک نشست ربوده‌شده حساب را از دست مالک خارج نکند).
                    if (!ActorIsSuperAdmin || _currentUser.CurrentUser.UserId != existing.Id)
                        return Ok(Denied());
                    userDto.RoleId = existing.RoleId;
                    userDto.Mobile = existing.Mobile;
                    userDto.Locked = false;
                }
                else if (!ActorIsSuperAdmin)
                {
                    // انتخاب نقش با همان مجوز User/Put مجاز است؛ شماره‌ی حساب ادمین اصلی به حساب دیگری منتقل نمی‌شود.
                    if (SuperAdminIdentity.IsSuperAdminMobile(userDto.Mobile, _configuration))
                        return Ok(Denied());
                }
            }
            var dto = userService.UpdateDto(userDto);
            return Ok(dto);
        }

        /// <summary>فهرست نقش‌های فرم ویرایش کاربر با همان مجوز User/Put، بدون نیاز به User/Get یا Role/Get</summary>
        [HttpGet("roles-for-edit")]
        [ProducesResponseType(typeof(BaseSearchDto<RoleDto>), 200)]
        public IActionResult Put() => Get();

        /// <summary>فهرست نقش‌های فرم ساخت کاربر با همان مجوز User/Post، بدون نیاز به User/Get یا Role/Get</summary>
        [HttpGet("roles-for-create")]
        [ProducesResponseType(typeof(BaseSearchDto<RoleDto>), 200)]
        public IActionResult Post() => Get();

        /// <summary>صفر کردن شمارندهٔ درخواست کد پیامکی با مجوز ویرایش کاربر</summary>
        [HttpPut("{id:long}/reset-otp-try-count")]
        [ActionName(nameof(Put))]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> ResetOtpTryCount(long id)
        {
            return Ok(await userService.ResetOtpTryCountAsync(id, _currentUser.CurrentUser));
        }

        /// <summary>
        ///  حذف آیتم
        /// </summary>
        [HttpDelete]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Delete(long id)
        {
            var existing = (await userService.FindAsyncDto(id))?.Data;
            // حساب ادمین اصلی از پنل حذف نمی‌شود (نه توسط مدیرها و نه توسط خودش)
            if (existing != null && SuperAdminIdentity.IsSuperAdminMobile(existing.Mobile, _configuration))
                return Ok(Denied());
            var dto = userService.DeleteDto(id);
            return Ok(dto);
        }
    }

}
