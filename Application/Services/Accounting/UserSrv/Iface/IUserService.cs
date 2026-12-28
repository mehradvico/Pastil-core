using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Services.Accounting.UserSrv.Dto;
using Application.Services.Dto;
using Entities.Entities.Security;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Accounting.UserSrv.Iface
{
    public interface IUserService : ICommonSrv<User, UserDto>
    {
        UserVDto GetVDto(long userId);
        Task<BaseResultDto<UserDto>> FindSelfProfileAsync(long userId);
        /// <summary>ویرایش پروفایل توسط خود کاربر، با حفظ نقش و اطلاعات احراز هویت حساب.</summary>
        BaseResultDto UpdateSelfDto(UserDto dto);
        Task<BaseResultDto> UpdatePrimaryAdminProfileAsync(UserDto dto, CurrentUserDto actor, CancellationToken cancellationToken);
        Task<BaseResultDto> ResetOtpTryCountAsync(long userId, CurrentUserDto actor);
        public UserSearchDto Search(UserInputDto searchDto);
        Task<int> GetAppPresenceRemainingMsAsync(long userId, CancellationToken cancellationToken);
        Task<byte[]> ExportMobilesAsync(CancellationToken cancellationToken);
        Task<BaseResultDto> CheckUser(string token, long userId, string area, string controller, string action, long? tokenRoleId = null);
        /// <summary>
        /// مثل CheckUser، ولی هویت «ادمین اصلی» (SuperAdminIdentity) را هم از همان رکورد کاربرِ خوانده‌شده برمی‌گرداند
        /// تا OnTokenValidatedService بدون کوئری اضافه نشانه‌ی تأییدشده را روی درخواست بگذارد.
        /// </summary>
        Task<(BaseResultDto Result, bool IsSuperAdmin)> CheckUserWithIdentityAsync(string token, long userId, string area, string controller, string action, long? tokenRoleId = null);
        Task<BaseResultDto> SignIn(SignInDto user, string installationKeyHash = null);
        Task<BaseResultDto> SignUp(SignUpDto user);
        Task<BaseResultDto> ChangePassword(ChangePasswordDto user);
        Task<BaseResultDto> ForgetPassword(ForgetPasswordDto dto);
        Task<BaseResultDto> ResetPassword(ResetPasswordDto dto);
        Task<UserDto> GetByMobileDto(string mobile);
        Task<CurrentUserDto> GetByTokenDto(string token);
        /// <summary>همان CurrentUserDto ِ GetByTokenDto ولی برای یک کاربر مشخص (هویت مالک وقتی کارمند پنل به‌جای ارائه‌دهنده کار می‌کند).</summary>
        Task<CurrentUserDto> GetCurrentUserByIdAsync(long userId);
        List<UserVDto> GetWithRole(RoleEnum roleEnum);
        Task<BaseResultDto> UserDetail(UserDetailDto user);
        Task<BaseResultDto> UserRole(string mobile, bool forTarantula = false);
        Task<BaseResultDto> ChangeMobileRequestAsync(ChangeMobileDto dto);
        Task<BaseResultDto> ChangeMobileAsync(ChangeMobileDto dto);
        Task<BaseResultDto> ChangeEmailRequestAsync(ChangeEmailDto dto);
        Task<BaseResultDto> ChangeEmailAsync(ChangeEmailDto dto);
        Task<UserDto> GetUserByReferralCodeAsync(string referralCode);
        BaseResultDto<User> GetUserByMobile(string mobile);
        BaseResultDto<UserMinVDto> GetUserMinByMobile(string mobile);
    }
}
