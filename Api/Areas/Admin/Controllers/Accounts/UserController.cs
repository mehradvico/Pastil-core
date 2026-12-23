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
using System.Threading;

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
        private readonly IRoleService _roles;
        public UserController(IUserService user, ICurrentUserHelper currentUser, IRoleService roles)
        {
            this.userService = user;
            _currentUser = currentUser;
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

        /// <summary>زمان باقی‌ماندهٔ آخرین سیگنال حضور کاربر در اپ، بر حسب میلی‌ثانیه</summary>
        [HttpGet("{id:long}/app-presence")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Get(long id, CancellationToken cancellationToken)
        {
            var onlineForMs = await userService.GetAppPresenceRemainingMsAsync(id, cancellationToken);
            return Ok(new { onlineForMs });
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

        /// <summary>دریافت اکسل شماره‌های همراه کاربران</summary>
        [HttpGet("export-mobiles")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> ExportMobiles(CancellationToken cancellationToken)
        {
            var content = await userService.ExportMobilesAsync(cancellationToken);
            return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "pastil-user-mobiles.xlsx");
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
            if (userDto == null || (!ActorIsSuperAdmin && SuperAdminIdentity.IsPrimaryRole(userDto.RoleId)))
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
            if (userDto == null || (!ActorIsSuperAdmin && SuperAdminIdentity.IsPrimaryRole(userDto.RoleId)))
                return Ok(Denied());

            var existing = (await userService.FindAsyncDto(userDto.Id))?.Data;
            if (existing != null)
            {
                var targetIsSuperAdmin = SuperAdminIdentity.IsPrimaryRole(existing.RoleId);
                if (targetIsSuperAdmin)
                {
                    var actor = _currentUser.CurrentUser;
                    if (actor?.IsSuperAdmin != true)
                        return Ok(Denied());
                    if (actor.UserId != existing.Id)
                        return Ok(await userService.UpdatePrimaryAdminProfileAsync(userDto, actor, HttpContext.RequestAborted));

                    userDto.RoleId = existing.RoleId;
                    userDto.Mobile = existing.Mobile;
                    userDto.Locked = existing.Locked;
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

        /// <summary>بازنشانی شمارنده و محدودیت ساعتی ارسال کد پیامکی با مجوز ویرایش کاربر</summary>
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
            if (existing != null && SuperAdminIdentity.IsPrimaryRole(existing.RoleId))
                return Ok(Denied());
            var dto = userService.DeleteDto(id);
            return Ok(dto);
        }
    }

}
