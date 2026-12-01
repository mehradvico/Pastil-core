using Application.Common.Dto.Result;
using Application.Common.Helpers;
using Application.Common.Helpers.Iface;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Message;
using Application.Common.Security;
using Application.Services.Accounting.OtpVerifySrv.Dto;
using Application.Services.Accounting.OtpVerifySrv.Iface;
using Application.Services.Setting.MessageSenderSrv.Iface;
using AutoMapper;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Accounting.OtpVerifySrv
{
    public class OtpVerifyService : IOtpVerifyService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IMessageSenderService _messageSenderService;
        private readonly IRegixHelper RegixHelper;
        private readonly IMemoryCache _cache;

        public OtpVerifyService(IDataBaseContext _context, IMapper mapper, IMessageSenderService messageSenderService, IRegixHelper RegixHelper, IMemoryCache cache)
        {
            this._context = _context;
            this.mapper = mapper;
            this._messageSenderService = messageSenderService;
            this.RegixHelper = RegixHelper;
            this._cache = cache;

        }
        public async Task<BaseResultDto<OtpVerifyVDto>> InsertAsyncDto(OtpVerifyVDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<OtpVerifyVDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                {
                    return modelCheker;
                }
                else
                {
                    var errors = new List<Tuple<string, string>>();
                    if (string.IsNullOrEmpty(dto.Mobile) && string.IsNullOrEmpty(dto.Email))
                    {
                        return new BaseResultDto<OtpVerifyVDto>(false, Resource.Notification.PleaseEnterEitherMobileOrEmail, dto);
                    }
                    dto.Mobile = await dto.Mobile.ToEnglishDigitsAsync();
                    dto.Email = await dto.Email.ToEnglishDigitsAsync();
                    if (!string.IsNullOrEmpty(dto.Mobile) && !await RegixHelper.IsMobileAsync(dto.Mobile))
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheMobileNumberIsWrong, nameof(dto.Mobile)));
                    }
                    if (!string.IsNullOrEmpty(dto.Email) && !await RegixHelper.IsEmailAsync(dto.Email))
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheEmailAddressIsWrong, nameof(dto.Email)));
                    }

                    if (errors.Any())
                    {
                        return new BaseResultDto<OtpVerifyVDto>(isSuccess: false, messages: errors, dto);
                    }

                    var admin = dto.IsAdmin && dto.Type == MessageTypeEnum.Otp
                        ? await _context.Users.AsNoTracking()
                            .Include(user => user.Role).ThenInclude(role => role.Permissions)
                            .FirstOrDefaultAsync(user => !user.Deleted && !user.Locked &&
                                ((!string.IsNullOrEmpty(dto.Mobile) && user.Mobile == dto.Mobile) ||
                                 (!string.IsNullOrEmpty(dto.Email) && user.Email == dto.Email)))
                        : null;
                    var adminOtp = admin != null &&
                        (admin.RoleId == (long)RoleEnum.Admin ||
                         admin.Role?.Permissions?.Any(p => !p.Deleted && (p.Area == "Admin" ||
                             TarantulaDirectLogin.Matches(p.Area, p.Controller, p.Action))) == true);
                    if (dto.IsAdmin && dto.Type == MessageTypeEnum.Otp && !adminOtp)
                        return new BaseResultDto<OtpVerifyVDto>(false, Resource.Notification.AccessDenied, dto);
                    var codeLength = adminOtp ? 6 : dto.Type == MessageTypeEnum.Otp ? 4 : GenerateHelper.OtpLength;
                    var messageType = adminOtp ? MessageTypeEnum.AdminOtp : dto.Type;
                    var otpMobile = adminOtp ? admin.Mobile : dto.Mobile;
                    if (adminOtp)
                    {
                        // ورود با ایمیل هم کد پنل را به موبایلِ ثبت‌شده‌ی همان حساب می‌فرستد.
                        if (string.IsNullOrWhiteSpace(otpMobile) ||
                            !await _context.SmsSettings.AnyAsync(setting => setting.SmsType.Label == nameof(MessageTypeEnum.AdminOtp)))
                            return new BaseResultDto<OtpVerifyVDto>(false, Resource.Notification.SettingsAreNotComplete, dto);
                    }

                    // محدودیت هر گیرنده: ۱ کد در ۲ دقیقه و ۵ کد در ساعت (OtpSendRules)
                    var sendDecision = OtpSendRules.TryRegisterSend(_cache, string.IsNullOrEmpty(otpMobile) ? dto.Email : otpMobile, DateTime.Now);
                    if (!sendDecision.Allowed)
                    {
                        var message = sendDecision.Reason == OtpSendRules.BlockReason.TooSoon
                            ? string.Format(Resource.Pattern.OtpResendTooSoon, Math.Max(1, (int)Math.Ceiling(sendDecision.RetryAfter.TotalSeconds)))
                            : string.Format(Resource.Pattern.OtpHourlyLimitReached, Math.Max(1, (int)Math.Ceiling(sendDecision.RetryAfter.TotalMinutes)));
                        errors.Add(new Tuple<string, string>(message, nameof(dto.Code)));
                        return new BaseResultDto<OtpVerifyVDto>(isSuccess: false, messages: errors, dto);
                    }

                    var item = await _context.OtpVerifies.FirstOrDefaultAsync(s => (string.IsNullOrEmpty(otpMobile) == false && s.Mobile == otpMobile) || (string.IsNullOrEmpty(dto.Email) == false && s.Email == dto.Email));
                    var newCode = GenerateHelper.RandomDigit(codeLength);

                    if (item != null)
                    {
                        // بعد از ۳ بار درخواست کد (TryCount از ۰ شروع می‌شه، پس ۲ یعنی این چهارمین درخواسته)
                        // بدون ورود موفق، تا ۱۰ دقیقه اجازه‌ی درخواست کد جدید نداره - جلوگیری از تموم شدن
                        // شارژ پیامک با درخواست‌های پشت‌سرهم. زمان همون ۱۰ دقیقه‌ی از قبل موجوده.
                        if (item.TryCount > 1 && item.UpdateDate.AddMinutes(10) > DateTime.Now)
                        {
                            var timeSpan = (item.UpdateDate.AddMinutes(10) - DateTime.Now).Minutes;
                            if (timeSpan < 1) { timeSpan = 1; }
                            errors.Add(new Tuple<string, string>(string.Format(Resource.Pattern.TooManyOtpRequests, timeSpan), nameof(dto.Code)));
                            return new BaseResultDto<OtpVerifyVDto>(isSuccess: false, messages: errors, dto);
                        }
                        else if (item.UpdateDate.AddMinutes(10) < DateTime.Now)
                        {
                            item.TryCount = 0;
                        }
                        item.TryCount++;
                        item.UpdateDate = DateTime.Now;
                        item.Code = newCode;
                        item.Verify = null;
                        _context.OtpVerifies.Update(item);
                        _context.SaveChanges();

                    }
                    else
                    {
                        item = new OtpVerify();
                        item.Mobile = otpMobile;
                        item.Email = dto.Email;
                        item.Code = newCode;
                        item.TryCount = 0;
                        item.UpdateDate = DateTime.Now;
                        item.CreateDate = DateTime.Now;
                        await _context.OtpVerifies.AddAsync(item);
                        await _context.SaveChangesAsync();
                    }
                    //dto.Code = newCode;
                    await _messageSenderService.SendMessageAsync(messageType: messageType, mobileReceptor: otpMobile, emailReceptor: adminOtp ? null : dto.Email, token1: newCode);
                    dto.CodeLength = codeLength;
                    return new BaseResultDto<OtpVerifyVDto>(isSuccess: true, dto);
                }
            }
            catch (Exception ex)
            {
                return new BaseResultDto<OtpVerifyVDto>(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex), data: dto);
            }
        }
        public async Task<BaseResultDto> CheckVerify(OtpVerifyVDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<OtpVerifyVDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                {
                    return modelCheker;
                }
                else
                {
                    var errors = new List<Tuple<string, string>>();

                    dto.Mobile = await dto.Mobile.ToEnglishDigitsAsync();
                    dto.Email = await dto.Email.ToEnglishDigitsAsync();
                    dto.Code = await dto.Code.ToEnglishDigitsAsync();

                    if (!string.IsNullOrEmpty(dto.Mobile) && !await RegixHelper.IsMobileAsync(dto.Mobile))
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheMobileNumberIsWrong, nameof(dto.Mobile)));
                    }
                    if (!string.IsNullOrEmpty(dto.Email) && !await RegixHelper.IsEmailAsync(dto.Email))
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheEmailAddressIsWrong, nameof(dto.Email)));
                    }
                    if (string.IsNullOrEmpty(dto.Code))
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.PleaseEnterTheCode, nameof(dto.Code)));
                    }

                    if (errors.Any())
                    {
                        return new BaseResultDto(isSuccess: false, messages: errors);
                    }
                    var item = await _context.OtpVerifies.FirstOrDefaultAsync(s => (string.IsNullOrEmpty(dto.Mobile) == false && s.Mobile == dto.Mobile) || (string.IsNullOrEmpty(dto.Email) == false && s.Email == dto.Email));
                    if (item == null)
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.Unsuccess, nameof(dto.Mobile)));
                        return new BaseResultDto(isSuccess: false, messages: errors);

                    }
                    else
                    {
                        if (item.TryCount > 3 && item.UpdateDate.AddMinutes(10) > DateTime.Now)
                        {
                            var timeSpan = (item.UpdateDate.AddMinutes(10) - DateTime.Now).Minutes;
                            if (timeSpan < 1) { timeSpan = 1; }
                            errors.Add(new Tuple<string, string>(string.Format(Resource.Pattern.WrongVrifyCodeCount, timeSpan), nameof(dto.Mobile)));
                            return new BaseResultDto(isSuccess: false, messages: errors);
                        }
                        // هر حدس باید اول «نوبت» همین وضعیت را اتمی بگیرد (TryCount و Code همان که خواندیم)؛
                        // قبلاً صدها درخواست هم‌زمان همه با همان کد زنده مقایسه می‌شدند و شمارنده‌ی تلاش عملاً دور زده می‌شد.
                        var claimed = await _context.OtpVerifies
                            .Where(s => s.Id == item.Id && s.TryCount == item.TryCount && s.Code == item.Code)
                            .ExecuteUpdateAsync(set => set.SetProperty(s => s.TryCount, s => s.TryCount + 1));
                        if (claimed == 0)
                        {
                            errors.Add(new Tuple<string, string>(Resource.Notification.TheCodeIsWrong, nameof(dto.Code)));
                            return new BaseResultDto(isSuccess: false, messages: errors);
                        }
                        var now = DateTime.Now;
                        if (item.Code != dto.Code || item.UpdateDate < now.AddMinutes(-3))
                        {
                            var newCode = GenerateHelper.RandomDigit(GenerateHelper.OtpLength);
                            await _context.OtpVerifies.Where(s => s.Id == item.Id)
                                .ExecuteUpdateAsync(set => set
                                    .SetProperty(s => s.Code, newCode)
                                    .SetProperty(s => s.UpdateDate, now)
                                    .SetProperty(s => s.Verify, (bool?)false));
                            errors.Add(new Tuple<string, string>(Resource.Notification.TheCodeIsWrong, nameof(dto.Code)));
                            return new BaseResultDto(isSuccess: false, messages: errors);
                        }
                        await _context.OtpVerifies.Where(s => s.Id == item.Id)
                            .ExecuteUpdateAsync(set => set
                                .SetProperty(s => s.UpdateDate, now)
                                .SetProperty(s => s.Verify, (bool?)true)
                                .SetProperty(s => s.TryCount, 0));
                        var result = new OtpVerifyResultVDto();
                        result.Mobile = dto.Mobile;
                        result.Code = dto.Code;
                        var user = await _context.Users.FirstOrDefaultAsync(s => s.Mobile == dto.Mobile && s.Deleted == false);
                        if (user != null)
                        {
                            result.HasAccount = true;
                            if (user.TwoFactorEnabled)
                            {
                                result.TwoFactorEnabled = true;
                            }
                        }
                        return new BaseResultDto<OtpVerifyResultVDto>(isSuccess: true, result);
                    }

                }
            }
            catch (Exception ex)
            {
                return new BaseResultDto(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex));
            }
        }
        public async Task ConsumeAsync(string mobile, string email)
        {
            var newCode = GenerateHelper.RandomDigit(GenerateHelper.OtpLength);
            var now = DateTime.Now;
            await _context.OtpVerifies
                .Where(s => (string.IsNullOrEmpty(mobile) == false && s.Mobile == mobile) || (string.IsNullOrEmpty(email) == false && s.Email == email))
                .ExecuteUpdateAsync(set => set
                    .SetProperty(s => s.Code, newCode)
                    .SetProperty(s => s.Verify, (bool?)null)
                    .SetProperty(s => s.TryCount, 0)
                    .SetProperty(s => s.UpdateDate, now));
        }

        public async Task<BaseResultDto> IsVerified(OtpVerifyVDto dto)
        {
            var errors = new List<Tuple<string, string>>();
            dto.Mobile = await dto.Mobile.ToEnglishDigitsAsync();
            dto.Email = await dto.Email.ToEnglishDigitsAsync();
            dto.Code = await dto.Code.ToEnglishDigitsAsync();

            // کد چهاررقمی وب‌اپ نباید برای ورود پنل ادمین پذیرفته شود.
            if (dto.IsAdmin && dto.Code?.Length != 6)
                return new BaseResultDto(false, Resource.Notification.TheCodeIsWrong, nameof(dto.Code));

            if (!string.IsNullOrEmpty(dto.Mobile) && !await RegixHelper.IsMobileAsync(dto.Mobile))
            {
                errors.Add(new Tuple<string, string>(Resource.Notification.TheMobileNumberIsWrong, nameof(dto.Mobile)));
            }
            if (!string.IsNullOrEmpty(dto.Email) && !await RegixHelper.IsEmailAsync(dto.Email))
            {
                errors.Add(new Tuple<string, string>(Resource.Notification.TheEmailAddressIsWrong, nameof(dto.Email)));
            }
            if (string.IsNullOrEmpty(dto.Code))
            {
                errors.Add(new Tuple<string, string>(Resource.Notification.PleaseEnterTheCode, nameof(dto.Code)));
            }
            if (errors.Any())
            {
                return new BaseResultDto(isSuccess: false, messages: errors);
            }
            var item = await _context.OtpVerifies.FirstOrDefaultAsync(s => (string.IsNullOrEmpty(dto.Mobile) == false && s.Mobile == dto.Mobile) || (string.IsNullOrEmpty(dto.Email) == false && s.Email == dto.Email));
            var isVerified = false;
            if (item != null && item.Code == dto.Code && item.Verify == true && item.TryCount < 4 && item.UpdateDate.AddMinutes(5) > DateTime.Now)
            {
                isVerified = true;
            }
            else if (item != null && item.TryCount > 3 && item.UpdateDate.AddMinutes(10) > DateTime.Now)
            {
                var timeSpan = (item.UpdateDate.AddMinutes(10) - DateTime.Now).Minutes;
                if (timeSpan < 1) { timeSpan = 1; }
                errors.Add(new Tuple<string, string>(string.Format(Resource.Pattern.WrongVrifyCodeCount, timeSpan), nameof(dto.Mobile)));
                return new BaseResultDto(isSuccess: false, messages: errors);
            }
            else if (item != null)
            {
                item.UpdateDate = DateTime.Now;
                item.TryCount++;
                _context.OtpVerifies.Update(item);
                _context.SaveChanges();
            }
            return new BaseResultDto(isSuccess: isVerified);
        }
    }
}
