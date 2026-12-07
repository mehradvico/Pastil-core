using Application.Common.Enumerable.Message;
using Application.Common.Dto.Result;
using Application.Common.Security;
using Application.Services.Accounting.UserTokenSrv;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Application.Services.Accounting.OtpVerifySrv.Dto;
using Application.Services.Accounting.OtpVerifySrv.Iface;
using Application.Services.Accounting.UserSrv.Dto;
using Application.Services.Accounting.UserSrv.Iface;
using Application.Services.Accounting.UserTokenSrv.Dto;
using Application.Services.Accounting.UserTokenSrv.Iface;
using Application.Services.Dto;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Controllers
{
    /// <summary>
    /// مدیریت حساب کاربری
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class AccountController : ControllerBase
    {
        private readonly IUserService userService;
        private readonly IUserTokenService userTokenService;
        private readonly IOtpVerifyService otpVerifyService;
        private readonly InstallationProofService proofs;
        private readonly RefreshRecoveryProtection recovery;
        private readonly ISecurityAudit audit;

        /// <summary> 
        /// مدیریت حساب کاربری
        /// </summary>
        public AccountController(IUserService userService, IUserTokenService userTokenService, IOtpVerifyService otpVerifyService,
            InstallationProofService proofs, RefreshRecoveryProtection recovery, ISecurityAudit audit)
        {
            this.userService = userService;
            this.userTokenService = userTokenService;
            this.otpVerifyService = otpVerifyService;
            this.proofs = proofs;
            this.recovery = recovery;
            this.audit = audit;
        }
        /// <summary>
        /// بررسی کاربر  SignUp=1,OneFactor = 2,TwoFactor = 3, Locked=4
        /// </summary>
        [HttpPost]
        [Route("userdetail")]
        [EnableRateLimiting("AccountLookup")]
        public async Task<IActionResult> Post(UserDetailDto dto)
        {

            var userDetail = await userService.UserDetail(dto);
            return Ok(userDetail);
        }
        /// <summary>
        /// نقش
        /// </summary>
        [HttpGet]
        [Route("userrole")]
        [EnableRateLimiting("AccountLookup")]
        public async Task<IActionResult> Get(string mobile, [FromQuery] bool forTarantula = false)
        {
            var userrole = await userService.UserRole(mobile, forTarantula);
            return Ok(userrole);
        }
        /// <summary>
        /// ورود به حساب کاربری
        /// </summary>
        [HttpPost]
        [Route("signin")]
        [Api.Filters.SessionContract]
        [EnableRateLimiting("AccountSignIn")]
        public async Task<IActionResult> Post(SignInDto dto)
        {
            if (!ModelState.IsValid || dto == null || string.IsNullOrWhiteSpace(dto.Mobile))
                return SessionResult(new SessionError(SessionError.Input), "SignIn");
            string? keyHash = null;
            if (Request.Headers.TryGetValue("DPoP", out var proof))
            {
                if (string.IsNullOrWhiteSpace(dto.Code) && string.IsNullOrWhiteSpace(dto.Password))
                    return SessionResult(new SessionError(SessionError.Input), "SignIn");
                if (!recovery.EnrollmentEnabled) return SessionResult(new SessionError(SessionError.Temporary), "SignIn");
                recovery.CheckEnrollmentConfiguration();
                keyHash = await proofs.VerifyAsync(proof.ToString(), "signin", InstallationProofService.Digest(dto.Mobile));
                if (keyHash == null) return SessionResult(new SessionError(SessionError.Proof), "SignIn");
            }
            var signIn = await userService.SignIn(dto, keyHash);
            if (keyHash != null && !signIn.IsSuccess && signIn is not SessionError)
                return SessionResult(new SessionError(SessionError.Credentials, signIn.Messages.FirstOrDefault()?.Item1), "SignIn");
            // Older callers read password/OTP business failures from the HTTP 200 envelope.
            if (keyHash == null && signIn is SessionError legacy && legacy.ErrorCode != SessionError.Permission)
                return Ok(signIn);
            return SessionResult(signIn, "SignIn");
        }
        /// <summary>گزینه‌های منبع آشنایی و مشخصات فیلد وابسته در فرم ثبت‌نام.</summary>
        [HttpGet("referral-sources")]
        public BaseResultDto<IReadOnlyList<ReferralSourceOptionDto>> GetReferralSources() =>
            new(true, ReferralSourceOptionDto.Options);

        /// <summary>
        /// ثبت نام حساب کاربری
        /// </summary>
        [HttpPost]
        [Route("signup")]
        [EnableRateLimiting("AccountSignIn")]
        public async Task<IActionResult> Post(SignUpDto dto)
        {
            if (dto == null || !ModelState.IsValid)
                return BadRequest(new BaseResultDto(false, Resource.Notification.InvalidData));
            var signUp = await userService.SignUp(dto);
            return Ok(signUp);
        }
        /// <summary>
        /// دریافت کد
        /// </summary>
        [HttpPost]
        [Route("otp")]
        [EnableRateLimiting("OtpSend")]
        public async Task<IActionResult> Post(OtpVerifyVDto dto)
        {
            dto.Type = MessageTypeEnum.Otp;
            var otp = await otpVerifyService.InsertAsyncDto(dto);
            return Ok(otp);
        }
        /// <summary>
        /// بررسی کد
        /// </summary>
        [HttpPost]
        [Route("CheckOtp")]
        [EnableRateLimiting("OtpVerify")]
        public async Task<IActionResult> CheckOtp(OtpVerifyVDto dto)
        {
            var otp = await otpVerifyService.CheckVerify(dto);
            return Ok(otp);
        }
        /// <summary>
        /// تغییر رمز عبور
        /// </summary>
        [HttpPost]
        [Route("changepassword")]
        [EnableRateLimiting("AccountRecovery")]
        public async Task<IActionResult> Post(ChangePasswordDto dto)
        {
            var signUp = await userService.ChangePassword(dto);
            return Ok(signUp);
        }
        /// <summary>
        /// فراموشی رمز عبور
        /// </summary>
        [HttpPost]
        [Route("forgetpassword")]
        [EnableRateLimiting("AccountRecovery")]
        public async Task<IActionResult> Post(ForgetPasswordDto dto)
        {
            var forget = await userService.ForgetPassword(dto);
            return Ok(forget);
        }
        /// <summary>
        /// بازنویسی رمز عبور
        /// </summary>
        [HttpPost]
        [Route("resetpassword")]
        [EnableRateLimiting("AccountRecovery")]
        public async Task<IActionResult> Post(ResetPasswordDto dto)
        {
            var reset = await userService.ResetPassword(dto);
            return Ok(reset);
        }
        /// <summary>
        /// دریافت توکن جدید
        /// </summary>
        [HttpPost]
        [Route("refreshtoken")]
        [Api.Filters.SessionContract]
        [EnableRateLimiting("RefreshToken")]
        public async Task<IActionResult> Post(RefreshTokenDto dto)
        {
            if (!ValidRefreshInput(dto)) return SessionResult(new SessionError(SessionError.Input), "RefreshToken");
            Guid? operation = null;
            string? keyHash = null;
            var hasOperation = Request.Headers.TryGetValue("Idempotency-Key", out var key);
            var hasProof = Request.Headers.TryGetValue("DPoP", out var proof);
            if (hasOperation || hasProof)
            {
                if (!hasOperation || key.Count != 1 || !Guid.TryParseExact(key.ToString(), "D", out var id) || id == Guid.Empty)
                    return SessionResult(new SessionError(SessionError.Input), "RefreshToken");
                if (!hasProof) return SessionResult(new SessionError(SessionError.Proof), "RefreshToken");
                operation = id;
                try
                {
                    keyHash = await proofs.VerifyAsync(proof.ToString(), "refreshtoken", InstallationProofService.InputHash(dto), id);
                }
                catch (Exception)
                {
                    audit.Failure("RefreshToken", detail: SessionError.Temporary);
                    throw;
                }
                if (keyHash == null) return SessionResult(new SessionError(SessionError.Proof), "RefreshToken");
            }
            return SessionResult(await userTokenService.RefreshTokenAsync(dto, keyHash, operation));
        }

        [HttpGet("session-capabilities")]
        public IActionResult SessionCapabilities()
        {
            if (recovery.EnrollmentEnabled) recovery.CheckEnrollmentConfiguration();
            return Ok(new { refreshRecovery = recovery.EnrollmentEnabled, protocol = "dpop-v1",
                algorithm = "ES256", recoveryWindowHours = RefreshRecoveryProtection.WindowHours });
        }

        private bool ValidRefreshInput(RefreshTokenDto? dto) => ModelState.IsValid && dto != null &&
            (dto.Token == null || dto.Token.Length <= 16384) &&
            !string.IsNullOrWhiteSpace(dto.RefreshToken) && dto.RefreshToken.Length <= 512 &&
            (dto.DeviceId == null || dto.DeviceId.Length <= 200);

        private IActionResult SessionResult(BaseResultDto result, string? eventName = null)
        {
            if (result is not SessionError error) return Ok(result);
            if (eventName != null) audit.Failure(eventName, detail: error.ErrorCode);
            return StatusCode(error.HttpStatus(), error);
        }

        /// <summary>
        /// خروج از حساب کاربری
        /// </summary>
        [HttpPost]
        [Route("signout")]
        [Api.Filters.SessionContract]
        [EnableRateLimiting("RefreshToken")]
        public async Task<IActionResult> SignOutSession([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RefreshTokenDto? pair = null)
        {
            var hasProof = Request.Headers.TryGetValue("DPoP", out var proof);
            if (hasProof)
            {
                if (!ValidRefreshInput(pair) || string.IsNullOrWhiteSpace(pair!.Token))
                    return SessionResult(new SessionError(SessionError.Input), "SignOut");
                var keyHash = await proofs.VerifyAsync(proof.ToString(), "signout", InstallationProofService.InputHash(pair!));
                if (keyHash == null) return SessionResult(new SessionError(SessionError.Proof), "SignOut");
                return SessionResult(await userTokenService.SignOutBoundAsync(pair!, keyHash), "SignOut");
            }
            if (pair != null || !ModelState.IsValid)
            {
                if (!ValidRefreshInput(pair)) return SessionResult(new SessionError(SessionError.Input), "SignOut");
                return SessionResult(await userTokenService.SignOutWithRefreshAsync(pair!), "SignOut");
            }
            var accessToken = await HttpContext.GetTokenAsync("access_token");
            return SessionResult(await userTokenService.SignOut(accessToken), "SignOut");
        }
    }
}
