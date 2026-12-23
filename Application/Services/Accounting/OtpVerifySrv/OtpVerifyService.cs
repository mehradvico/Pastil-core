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
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Accounting.OtpVerifySrv
{
    public class OtpVerifyService : IOtpVerifyService
    {
        private const int CustomerLoginCodeLength = 4;
        private const int AdminPanelCodeLength = 6;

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

        public void ResetSendHistory(string mobile) => OtpSendRules.ResetSendHistory(_cache, mobile);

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

                    var account = dto.Type == MessageTypeEnum.Otp
                        ? await _context.Users.AsNoTracking()
                            .Include(user => user.Role).ThenInclude(role => role.Permissions)
                            .FirstOrDefaultAsync(user => !user.Deleted && !user.Locked &&
                                ((!string.IsNullOrEmpty(dto.Mobile) && user.Mobile == dto.Mobile) ||
                                 (!string.IsNullOrEmpty(dto.Email) && user.Email == dto.Email)))
                        : null;
                    var hasAdminAccess = SuperAdminIdentity.HasAdminPanelAccess(account);
                    var adminPanelOtp = dto.IsAdmin && (hasAdminAccess || SuperAdminIdentity.HasTarantulaAccess(account));
                    if (dto.IsAdmin && dto.Type == MessageTypeEnum.Otp && !adminPanelOtp)
                        return new BaseResultDto<OtpVerifyVDto>(false, Resource.Notification.AccessDenied, dto);
                    // Keep both ways of signing in to an admin account separate from recovery codes.
                    var isAdminLoginCode = hasAdminAccess || adminPanelOtp;
                    var codeLength = adminPanelOtp ? AdminPanelCodeLength :
                        dto.Type == MessageTypeEnum.Otp ? CustomerLoginCodeLength : GenerateHelper.OtpLength;
                    var messageType = adminPanelOtp ? MessageTypeEnum.AdminOtp : dto.Type;
                    var otpMobile = isAdminLoginCode ? account.Mobile : dto.Mobile;
                    if (isAdminLoginCode && string.IsNullOrWhiteSpace(otpMobile))
                        return new BaseResultDto<OtpVerifyVDto>(false, Resource.Notification.SettingsAreNotComplete, dto);
                    if (adminPanelOtp &&
                        !await _context.SmsSettings.AnyAsync(setting => setting.SmsType.Label == nameof(MessageTypeEnum.AdminOtp)))
                    {
                        return new BaseResultDto<OtpVerifyVDto>(false, Resource.Notification.SettingsAreNotComplete, dto);
                    }

                    var sendDecision = OtpSendRules.TryRegisterSend(_cache, string.IsNullOrEmpty(otpMobile) ? dto.Email : otpMobile, DateTime.Now);
                    if (!sendDecision.Allowed)
                    {
                        var message = sendDecision.Reason == OtpSendRules.BlockReason.TooSoon
                            ? string.Format(Resource.Pattern.OtpResendTooSoon, Math.Max(1, (int)Math.Ceiling(sendDecision.RetryAfter.TotalSeconds)))
                            : string.Format(Resource.Pattern.OtpHourlyLimitReached, Math.Max(1, (int)Math.Ceiling(sendDecision.RetryAfter.TotalMinutes)));
                        errors.Add(new Tuple<string, string>(message, nameof(dto.Code)));
                        return new BaseResultDto<OtpVerifyVDto>(isSuccess: false, messages: errors, dto);
                    }

                    var otpEmail = isAdminLoginCode ? account.Email : dto.Email;
                    await using var transaction = isAdminLoginCode ? await _context.BeginTransactionAsync() : null;
                    if (isAdminLoginCode)
                        await _context.AcquireTransactionLockAsync($"admin-otp:{account.Id}");
                    var item = await _context.OtpVerifies.FirstOrDefaultAsync(s => isAdminLoginCode
                        ? s.IsAdminLoginCode && s.Mobile == otpMobile
                        : !s.IsAdminLoginCode && ((!string.IsNullOrEmpty(otpMobile) && s.Mobile == otpMobile) ||
                            (!string.IsNullOrEmpty(otpEmail) && s.Email == otpEmail)));
                    var newCode = GenerateHelper.RandomDigit(codeLength);

                    if (item != null)
                    {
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
                        item.Email = otpEmail ?? item.Email;
                        item.Verify = null;
                        _context.OtpVerifies.Update(item);
                        _context.SaveChanges();

                    }
                    else
                    {
                        item = new OtpVerify();
                        item.Mobile = otpMobile;
                        item.Email = otpEmail;
                        item.Code = newCode;
                        item.IsAdminLoginCode = isAdminLoginCode;
                        item.TryCount = 0;
                        item.UpdateDate = DateTime.Now;
                        item.CreateDate = DateTime.Now;
                        await _context.OtpVerifies.AddAsync(item);
                        await _context.SaveChangesAsync();
                    }
                    if (transaction != null)
                        await transaction.CommitAsync();
                    await _messageSenderService.SendMessageAsync(messageType: messageType, mobileReceptor: otpMobile, emailReceptor: isAdminLoginCode ? null : dto.Email, token1: newCode);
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
                    else if (dto.IsAdmin && dto.Code.Length != AdminPanelCodeLength)
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheCodeIsWrong, nameof(dto.Code)));
                    }

                    if (errors.Any())
                    {
                        return new BaseResultDto(isSuccess: false, messages: errors);
                    }
                    var item = await _context.OtpVerifies
                        .Where(s => (!dto.IsAdmin || s.IsAdminLoginCode) &&
                            (!s.IsAdminLoginCode || (s.Code != null && s.Code.Length == dto.Code.Length)) &&
                            ((!string.IsNullOrEmpty(dto.Mobile) && s.Mobile == dto.Mobile) ||
                             (!string.IsNullOrEmpty(dto.Email) && s.Email == dto.Email)))
                        .OrderByDescending(s => s.Code == dto.Code)
                        .ThenByDescending(s => s.IsAdminLoginCode)
                        .ThenByDescending(s => s.UpdateDate)
                        .FirstOrDefaultAsync();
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
                        var claimed = await _context.OtpVerifies
                            .Where(s => s.Id == item.Id && s.TryCount == item.TryCount &&
                                s.Code == item.Code && s.UpdateDate == item.UpdateDate)
                            .ExecuteUpdateAsync(set => set.SetProperty(s => s.TryCount, s => s.TryCount + 1));
                        if (claimed == 0)
                        {
                            errors.Add(new Tuple<string, string>(Resource.Notification.TheCodeIsWrong, nameof(dto.Code)));
                            return new BaseResultDto(isSuccess: false, messages: errors);
                        }
                        var now = DateTime.Now;
                        if (item.Code != dto.Code || item.UpdateDate < now.AddMinutes(-3))
                        {
                            var newCode = item.IsAdminLoginCode ? null : GenerateHelper.RandomDigit(GenerateHelper.OtpLength);
                            await _context.OtpVerifies.Where(s => s.Id == item.Id &&
                                s.Code == item.Code && s.UpdateDate == item.UpdateDate && s.TryCount == item.TryCount + 1)
                                .ExecuteUpdateAsync(set => set
                                    .SetProperty(s => s.Code, newCode)
                                    .SetProperty(s => s.UpdateDate, now)
                                    .SetProperty(s => s.Verify, (bool?)false));
                            errors.Add(new Tuple<string, string>(Resource.Notification.TheCodeIsWrong, nameof(dto.Code)));
                            return new BaseResultDto(isSuccess: false, messages: errors);
                        }
                        var verified = await _context.OtpVerifies.Where(s => s.Id == item.Id &&
                                s.Code == item.Code && s.UpdateDate == item.UpdateDate && s.TryCount == item.TryCount + 1)
                            .ExecuteUpdateAsync(set => set
                                .SetProperty(s => s.UpdateDate, s => s.IsAdminLoginCode ? s.UpdateDate : now)
                                .SetProperty(s => s.Verify, (bool?)true)
                                .SetProperty(s => s.TryCount, 0));
                        if (verified == 0)
                            return new BaseResultDto(false, Resource.Notification.TheCodeIsWrong, nameof(dto.Code));
                        var result = new OtpVerifyResultVDto();
                        result.Mobile = item.IsAdminLoginCode ? item.Mobile : dto.Mobile;
                        result.Code = dto.Code;
                        var user = await _context.Users.Include(s => s.Role).ThenInclude(role => role.Permissions)
                            .FirstOrDefaultAsync(s => s.Mobile == result.Mobile && !s.Deleted);
                        if (user != null)
                        {
                            result.HasAccount = true;
                            if (user.TwoFactorEnabled || SuperAdminIdentity.HasAdminPanelAccess(user))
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
                .Where(s => !s.IsAdminLoginCode && ((!string.IsNullOrEmpty(mobile) && s.Mobile == mobile) ||
                    (!string.IsNullOrEmpty(email) && s.Email == email)))
                .ExecuteUpdateAsync(set => set
                    .SetProperty(s => s.Code, newCode)
                    .SetProperty(s => s.Verify, (bool?)null)
                    .SetProperty(s => s.TryCount, 0)
                    .SetProperty(s => s.UpdateDate, now));
        }

        public async Task<bool> TryConsumeAdminLoginCodeAsync(string mobile, string code, bool isPanelLogin = true)
        {
            var expectedLength = isPanelLogin ? AdminPanelCodeLength : CustomerLoginCodeLength;
            if (string.IsNullOrWhiteSpace(mobile) || code?.Length != expectedLength) return false;
            var cutoff = DateTime.Now.AddMinutes(-3);
            var changed = await _context.OtpVerifies
                .Where(s => s.IsAdminLoginCode && s.Mobile == mobile && s.Code == code &&
                    s.Verify == true && s.TryCount < 4 && s.UpdateDate >= cutoff)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(s => s.Code, (string)null)
                    .SetProperty(s => s.Verify, (bool?)null));
            return changed == 1;
        }

        public async Task<BaseResultDto> IsVerified(OtpVerifyVDto dto)
        {
            var errors = new List<Tuple<string, string>>();
            dto.Mobile = await dto.Mobile.ToEnglishDigitsAsync();
            dto.Email = await dto.Email.ToEnglishDigitsAsync();
            dto.Code = await dto.Code.ToEnglishDigitsAsync();

            if (dto.IsAdmin && dto.Code?.Length != AdminPanelCodeLength)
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
            var item = await _context.OtpVerifies.FirstOrDefaultAsync(s => s.IsAdminLoginCode == dto.IsAdmin &&
                ((!string.IsNullOrEmpty(dto.Mobile) && s.Mobile == dto.Mobile) ||
                 (!string.IsNullOrEmpty(dto.Email) && s.Email == dto.Email)));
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
