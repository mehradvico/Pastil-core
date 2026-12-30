using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Enumerable.Message;
using Application.Common.Helpers;
using Application.Common.Helpers.Iface;
using Application.Common.Service;
using Application.Common.Security;
using Application.Common.Security.Iface;
using Application.Services.Accounting.OtpVerifySrv.Dto;
using Application.Services.Accounting.OtpVerifySrv.Iface;
using Application.Services.Accounting.UserSrv;
using Application.Services.Accounting.UserSrv.Dto;
using Application.Services.Accounting.UserSrv.Iface;
using Application.Services.Accounting.UserTokenSrv;
using Application.Services.Accounting.UserTokenSrv.Dto;
using Application.Services.Accounting.UserTokenSrv.Iface;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Dto;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Application.Services.Setting.BaseDetailSrv.Iface;
using Application.Services.Setting.MessageSenderSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.UserSrv
{
    public class UserService : CommonSrv<User, UserDto>, IUserService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IUserTokenService userTokenSevice;
        private readonly IOtpVerifyService otpVerifyService;
        private readonly IRegixHelper RegixHelper;
        private readonly IBaseDetailService _baseDetailService;
        private readonly IMessageSenderService _messageSenderService;
        private readonly IPushNotificationService _pushNotificationService;
        private readonly IUserPasswordService _passwordService;
        private readonly IClubPointIntegrationService _clubPointIntegrationService;
        private readonly Application.Common.Security.ISecurityAudit _audit;
        private readonly Application.Common.Security.ILoginThrottle _loginThrottle;

        public UserService(
            IDataBaseContext _context,
            IPushNotificationService pushNotificationService,
            IUserTokenService userTokenSevice,
            IOtpVerifyService otpVerifyService,
            IMapper mapper,
            IRegixHelper RegixHelper,
            IBaseDetailService baseDetailService,
            IMessageSenderService messageSenderService,
            IUserPasswordService passwordService,
            IClubPointIntegrationService clubPointIntegrationService,
            Application.Common.Security.ISecurityAudit audit,
            Application.Common.Security.ILoginThrottle loginThrottle) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            this.userTokenSevice = userTokenSevice;
            this.otpVerifyService = otpVerifyService;
            this.RegixHelper = RegixHelper;
            this._baseDetailService = baseDetailService;
            this._messageSenderService = messageSenderService;
            this._pushNotificationService = pushNotificationService;
            this._passwordService = passwordService;
            this._clubPointIntegrationService = clubPointIntegrationService;
            this._audit = audit;
            this._loginThrottle = loginThrottle;
        }
        public override Task<BaseResultDto<UserDto>> InsertAsyncDto(UserDto dto) => InsertUserAsync(dto, null);

        private async Task<BaseResultDto<UserDto>> InsertUserAsync(UserDto dto, RegistrationReferralResolution referral)
        {
            try
            {
                dto.Expertise = null;

                var modelCheker = ModelHelper<UserDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                {
                    return modelCheker;
                }
                else
                {
                    var errors = new List<Tuple<string, string>>();

                    dto.Mobile = await dto.Mobile.ToEnglishDigitsAsync();
                    if (!await RegixHelper.IsMobileAsync(dto.Mobile))
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheMobileNumberIsWrong, nameof(dto.Mobile)));
                    }
                    dto.Email = await dto.Email.ToEnglishDigitsAsync();
                    if (!string.IsNullOrEmpty(dto.Email) && !await RegixHelper.IsEmailAsync(dto.Email))
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheEmailAddressIsWrong, nameof(dto.Email)));
                    }
                    if (errors.Any())
                    {
                        return new BaseResultDto<UserDto>(isSuccess: false, messages: errors, dto);
                    }
                    if (!MobileIsUnique(dto.Mobile))
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheMobileNumberIsDuplicate, nameof(dto.Mobile)));
                    }
                    if (!string.IsNullOrEmpty(dto.Email) && !EmailIsUnique(dto.Email))
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheEmailAddressIsDuplicate, nameof(dto.Email)));
                    }
                    dto.Password = await dto.Password.ToEnglishDigitsAsync();
                    if (!string.IsNullOrEmpty(dto.Password) && !await RegixHelper.IsPassword(dto.Password))
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.ThePasswordIsWrong, nameof(dto.Password)));
                    }
                    if (errors.Any())
                    {
                        return new BaseResultDto<UserDto>(isSuccess: false, messages: errors, dto);
                    }

                    var item = mapper.Map<User>(dto);
                    item.Password = string.IsNullOrEmpty(dto.Password)
                        ? null
                        : _passwordService.HashPassword(item, dto.Password);
                    item.CreateDate = DateTime.Now;
                    item.ReferralCode = await ReferralCodeGenerator.CreateUserCodeAsync(_context);
                    item.RegistrationReferralSource = dto.RegistrationReferralSource;
                    item.RegistrationReferralOtherText = referral?.OtherText;
                    item.ReferredByGroomerId = referral?.GroomerId;
                    item.ReferredByCoachId = referral?.CoachId;
                    item.UsedReferralCode = dto.UsedReferralCode;
                    item.ReferredByUserId = dto.ReferredByUserId;
                    item.ReferredByClinicId = dto.ReferredByClinicId;
                    item.ReferredByStoreId = dto.ReferredByStoreId;

                    await _context.Users.AddAsync(item);
                    await _context.SaveChangesAsync();
                    dto.Id = item.Id;
                    dto.Password = null;
                    return new BaseResultDto<UserDto>(isSuccess: true, dto);
                }

            }
            catch (Exception ex)
            {
                return new BaseResultDto<UserDto>(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex), data: dto);
            }
        }


        public BaseResultDto UpdateSelfDto(UserDto dto) => UpdateUserDto(dto, selfUpdate: true);

        public override BaseResultDto UpdateDto(UserDto dto) => UpdateUserDto(dto, selfUpdate: false);

        private BaseResultDto UpdateUserDto(UserDto dto, bool selfUpdate)
        {
            try
            {
                var modelCheker = ModelHelper<UserDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                {
                    return modelCheker;
                }
                else
                {
                    var users = selfUpdate ? _context.Users.AsTracking() : _context.Users;
                    var item = users.FirstOrDefault(s => s.Id == dto.Id && !s.Deleted);
                    if (item == null)
                    {
                        return new BaseResultDto<UserDto>(
                            false,
                            Resource.Notification.NothingFound,
                            dto);
                    }

                    if (selfUpdate)
                    {
                        dto.Mobile = item.Mobile;
                        dto.Email = item.Email;
                        dto.RoleId = item.RoleId;
                        dto.Locked = item.Locked;
                        dto.Password = null;
                        dto.TwoFactorEnabled = item.TwoFactorEnabled || dto.TwoFactorEnabled;
                    }

                    var errors = new List<Tuple<string, string>>();
                    dto.Mobile = dto.Mobile.ToEnglishDigitsAsync().Result;

                    if (selfUpdate && dto.BirthDate is DateTime birth &&
                        (birth.Date > Application.Services.MarketingSrv.MarketingQuietHours.TehranNow().Date ||
                         birth.Date < new System.Globalization.PersianCalendar().MinSupportedDateTime.Date))
                        errors.Add(Tuple.Create("تاریخ تولد معتبر نیست.", nameof(dto.BirthDate)));

                    if (!RegixHelper.IsMobileAsync(dto.Mobile).Result)
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheMobileNumberIsWrong, nameof(dto.Mobile)));
                    }

                    if (!string.IsNullOrEmpty(dto.Email) && !RegixHelper.IsEmailAsync(dto.Email).Result)
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheEmailAddressIsWrong, nameof(dto.Email)));
                    }

                    if (errors.Any())
                    {
                        return new BaseResultDto<UserDto>(isSuccess: false, messages: errors, dto);
                    }

                    if (dto.Mobile != item.Mobile && (!MobileIsUnique(dto.Mobile)))
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheMobileNumberIsDuplicate, nameof(dto.Mobile)));
                    }

                    if (!string.IsNullOrEmpty(dto.Email) &&
                        dto.Email != item.Email &&
                        !EmailIsUnique(dto.Email))
                    {
                        errors.Add(new Tuple<string, string>(Resource.Notification.TheEmailAddressIsDuplicate, nameof(dto.Email)));
                    }

                    if (errors.Any())
                    {
                        return new BaseResultDto(isSuccess: false, messages: errors);
                    }

                    var assignedExpertise = VenueAssignedExpertiseAsync(item.Id).GetAwaiter().GetResult();

                    var canSetExpertise = CanHaveExpertise(item.Id);
                    if (string.IsNullOrWhiteSpace(assignedExpertise) &&
                        !canSetExpertise &&
                        !string.IsNullOrWhiteSpace(dto.Expertise))
                    {
                        return new BaseResultDto<UserDto>(
                            false,
                            Resource.Notification.UserExpertiseOnlyForProviderOwnerOrApprovedMember,
                            nameof(dto.Expertise),
                            dto);
                    }

                    dto.Expertise = !string.IsNullOrWhiteSpace(assignedExpertise)
                        ? canSetExpertise
                            ? assignedExpertise
                            : item.Expertise
                        : canSetExpertise
                            ? dto.Expertise?.Trim()
                            : null;

                    var passwordHash = item.Password;
                    if (!string.IsNullOrEmpty(dto.Password))
                    {
                        dto.Password = dto.Password.ToEnglishDigitsAsync().Result;
                        if (!RegixHelper.IsPassword(dto.Password).Result)
                        {
                            errors.Add(new Tuple<string, string>(Resource.Notification.ThePasswordIsWrong, nameof(dto.Password)));
                        }
                        if (errors.Any())
                        {
                            return new BaseResultDto<UserDto>(isSuccess: false, messages: errors, dto);
                        }
                        passwordHash = _passwordService.HashPassword(item, dto.Password);
                    }

                    var createDate = item.CreateDate;
                    mapper.Map(dto, item);
                    if (selfUpdate && dto.BirthDateSpecified)
                        item.BirthDate = dto.BirthDate?.Date;
                    item.Password = passwordHash;
                    item.CreateDate = createDate;
                    item.ReferralCode = item.ReferralCode;

                    if (!selfUpdate)
                    {
                        _context.Users.Update(item);
                        _context.Entry(item).Property(nameof(User.BirthDate)).IsModified = false;
                    }
                    _context.SaveChanges();
                    return new BaseResultDto(isSuccess: true);
                }
            }
            catch (Exception ex)
            {
                return new BaseResultDto(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex));
            }
        }


        public async Task<BaseResultDto> UpdatePrimaryAdminProfileAsync(
            UserDto dto, CurrentUserDto actor, CancellationToken cancellationToken)
        {
            if (actor?.IsSuperAdmin != true || actor.UserId <= 0)
                return new BaseResultDto(false, Resource.Notification.AccessDenied);

            var validation = ModelHelper<UserDto>.ModelErrors(dto);
            if (!validation.IsSuccess)
                return new BaseResultDto(false, validation.Messages);

            var updated = await _context.Users
                .Where(user => user.Id == dto.Id && !user.Deleted && user.RoleId == (long)RoleEnum.PrimaryAdmin)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(user => user.FirstName, dto.FirstName)
                    .SetProperty(user => user.LastName, dto.LastName)
                    .SetProperty(user => user.IsFemale, dto.IsFemale)
                    .SetProperty(user => user.PictureId, dto.PictureId),
                    cancellationToken);
            if (updated == 0)
                return new BaseResultDto(false, Resource.Notification.UserNotFound);

            _audit.Success("UpdatePrimaryAdminProfile", actor.UserId, detail: $"targetUserId={dto.Id}");
            return new BaseResultDto(true);
        }

        public async Task<BaseResultDto> ResetOtpTryCountAsync(long userId, CurrentUserDto actor)
        {
            if (actor == null || actor.UserId <= 0)
                return new BaseResultDto(false, Resource.Notification.AccessDenied);

            var userQuery = _context.Users.Where(user => user.Id == userId && !user.Deleted);
            var target = await userQuery.Select(user => new { user.Mobile, user.RoleId }).SingleOrDefaultAsync();
            if (target == null || string.IsNullOrWhiteSpace(target.Mobile))
                return new BaseResultDto(false, Resource.Notification.UserNotFound);
            if (SuperAdminIdentity.IsPrimaryRole(target.RoleId) && !actor.IsSuperAdmin)
                return new BaseResultDto(false, Resource.Notification.AccessDenied);

            var allowedTarget = userQuery.Where(user => user.Mobile == target.Mobile &&
                (actor.IsSuperAdmin || user.RoleId != (long)RoleEnum.PrimaryAdmin));
            var otpMobile = target.Mobile.ToEnglishDigits();
            var updated = await _context.OtpVerifies
                .Where(otp => otp.Mobile == otpMobile && allowedTarget.Any())
                .ExecuteUpdateAsync(set => set.SetProperty(otp => otp.TryCount, 0));

            if (updated == 0 && !await allowedTarget.AnyAsync())
                return new BaseResultDto(false, Resource.Notification.UserNotFound);

            otpVerifyService.ResetSendHistory(otpMobile);
            _audit.Success("ResetOtpTryCount", actor.UserId, detail: $"targetUserId={userId}");
            return new BaseResultDto(true);
        }

        public UserVDto GetVDto(long userId)
        {
            var user = _context.Users
                .Include(s => s.UserCurrentLocation).ThenInclude(s => s.City)
                .Include(s => s.UserCurrentLocation).ThenInclude(s => s.Neighborhood)
                .FirstOrDefault(s => s.Id == userId);
            return mapper.Map<UserVDto>(user);
        }
        bool MobileIsUnique(string mobile)
        {
            var result = GetUserByMobile(mobile);
            if (result.IsSuccess)
                return false;
            return true;
        }
        public BaseResultDto<User> GetUserByMobile(string mobile)
        {
            var user = _context.Users.FirstOrDefault(x => x.Mobile == mobile && !x.Deleted);
            if (user == null)
            {
                return new BaseResultDto<User>(false, Resource.Notification.NothingFound, null);
            }

            return new BaseResultDto<User>(true, user);
        }

        public BaseResultDto<UserMinVDto> GetUserMinByMobile(string mobile)
        {
            var user = _context.Users.FirstOrDefault(x => x.Mobile == mobile && !x.Deleted);
            if (user == null)
            {
                return new BaseResultDto<UserMinVDto>(false, Resource.Notification.NothingFound, null);
            }

            return new BaseResultDto<UserMinVDto>(true, mapper.Map<UserMinVDto>(user));
        }
        bool EmailIsUnique(string email)
        {
            var item = GetUserByEmail(email);
            if (item == null)
                return true;
            return false;
        }
        User GetUserByEmail(string email)
        {
            return _context.Users.FirstOrDefault(x => x.Email == email);
        }
        public UserSearchDto Search(UserInputDto searchDto)
        {
            var query = _context.Users
                .Include(s => s.Role)
                .Include(s => s.Picture)
                .Include(s => s.UserCurrentLocation).ThenInclude(s => s.City)
                .Include(s => s.UserCurrentLocation).ThenInclude(s => s.Neighborhood)
                .AsQueryable();
            if (searchDto.RoleId.HasValue)
            {
                query = query.Where(s => s.RoleId == searchDto.RoleId);
            }
            else if (searchDto.RoleEnum.HasValue)
            {
                query = FilterByRole(query, searchDto.RoleEnum.Value);
            }
            if (!string.IsNullOrEmpty(searchDto.Q))
            {
                query = query.Where(s => s.FirstName.Contains(searchDto.Q) || s.LastName.Contains(searchDto.Q) || s.Mobile.Contains(searchDto.Q));
            }
            if (searchDto.SortBy != Common.Enumerable.SortEnum.Default)
            {
                switch (searchDto.SortBy)
                {
                    case Common.Enumerable.SortEnum.Default:
                        {
                            query = query.OrderByDescending(s => s.Id);

                            break;
                        }
                    case Common.Enumerable.SortEnum.New:
                        {
                            query = query.OrderByDescending(s => s.Id);
                            break;
                        }
                    case Common.Enumerable.SortEnum.Old:
                        {
                            query = query.OrderBy(s => s.Id);
                            break;
                        }
                    case Common.Enumerable.SortEnum.Name:
                        {
                            query = query.OrderByDescending(s => s.LastName);
                            break;
                        }

                    default:
                        break;
                }
            }

            var result = new UserSearchDto(searchDto, query, mapper);
            if (!searchDto.IncludePetSummary || result.List.Count == 0)
                return result;

            var userIds = result.List.Select(user => user.Id).ToArray();
            var petCounts = _context.UserPets.AsNoTracking()
                .Where(pet => userIds.Contains(pet.UserId) && pet.Active && !pet.Deleted)
                .GroupBy(pet => new { pet.UserId, PetName = pet.Pet.Name })
                .Select(pets => new { pets.Key.UserId, Name = pets.Key.PetName, Count = pets.Count() })
                .OrderBy(pets => pets.Name)
                .ToList()
                .ToLookup(pets => pets.UserId, pets => new UserPetTypeCountDto(pets.Name, pets.Count));

            foreach (var user in result.List)
                user.PetSummary = petCounts[user.Id].ToArray();

            return result;
        }

        public async Task<int> GetAppPresenceRemainingMsAsync(long userId, CancellationToken cancellationToken)
        {
            const int presenceTimeoutSeconds = 45;
            var now = DateTime.UtcNow;
            var cutoff = now.AddSeconds(-presenceTimeoutSeconds);
            var lastHeartbeat = await _context.UserActivityEvents.AsNoTracking()
                .Where(item => item.UserId == userId && item.CreateDate > cutoff && item.CreateDate <= now &&
                    item.Type == "heartbeat" && (item.Platform == "pwa" || item.Platform == "android" || item.Platform == "ios"))
                .OrderByDescending(item => item.CreateDate)
                .Select(item => (DateTime?)item.CreateDate)
                .FirstOrDefaultAsync(cancellationToken);

            return lastHeartbeat.HasValue
                ? Math.Max(0, (int)(lastHeartbeat.Value.AddSeconds(presenceTimeoutSeconds) - DateTime.UtcNow).TotalMilliseconds)
                : 0;
        }

        public async Task<byte[]> ExportMobilesAsync(CancellationToken cancellationToken)
        {
            var mobiles = await _context.Users
                .Where(user => !user.Deleted && user.Mobile != null && user.Mobile != "")
                .Select(user => user.Mobile)
                .ToListAsync(cancellationToken);

            return UserMobileExcel.Create(mobiles, cancellationToken);
        }

        public async Task<BaseResultDto> CheckUser(string token, long userId, string area, string controller, string action, long? tokenRoleId = null)
            => (await CheckUserWithIdentityAsync(token, userId, area, controller, action, tokenRoleId)).Result;

        public async Task<(BaseResultDto Result, bool IsSuperAdmin)> CheckUserWithIdentityAsync(string token, long userId, string area, string controller, string action, long? tokenRoleId = null)
        {
            var hashed = token.Tosha256Hash();
            var sessions = _context.UserTokens.Include(s => s.User).ThenInclude(s => s.Role)
                .ThenInclude(s => s.Permissions).AsQueryable();
            // Uploads need the same role and MFA checks, but never use the user's stores.
            // Avoid multiplying permission rows by stores or tracking them during the media insert.
            if (string.IsNullOrEmpty(area) && action == "Post" && controller is ("PictureUpload" or "FileUpload"))
                sessions = sessions.AsNoTracking();
            else
                sessions = sessions.Include(s => s.User).ThenInclude(s => s.Stores.Where(a => a.Active));

            var userToken = await sessions.FirstOrDefaultAsync(x => x.UserId == userId && x.TokenHash == hashed);
            if (userToken == null)
                return (new SessionError(SessionError.Token), false);
            var tokenIsDeleted = userToken.Deleted == true;
            if (tokenIsDeleted && userToken.TokenExp >= DateTime.UtcNow)
            {
                var graceStart = DateTime.UtcNow - TokenRotationPolicy.AccessGracePeriod;
                tokenIsDeleted = !await _context.UserTokens.AnyAsync(t =>
                    t.RotatedFromTokenId == userToken.Id && !t.Deleted && t.CreateDate >= graceStart);
            }
            if (tokenIsDeleted || userToken.TokenExp <= DateTime.UtcNow)
                return (new SessionError(SessionError.AccessExpired), false);
            if (userToken.User.Deleted || userToken.User.Locked)
                return (new SessionError(SessionError.Account), false);

            var customerMfaVerified = SuperAdminIdentity.HasCustomerMfa(userToken);
            var sessionRoleId = customerMfaVerified ? (long)RoleEnum.Customer : userToken.User.RoleId;
            if (tokenRoleId.HasValue && tokenRoleId.Value != sessionRoleId)
                return (new SessionError(SessionError.Token), false);

            var panelMfaVerified = PanelSessionDevice.HasVerifiedMfa(userToken);
            if (SuperAdminIdentity.HasAdminPanelAccess(userToken.User) && !panelMfaVerified && !customerMfaVerified)
                return (new SessionError(SessionError.Expired), false);
            var isSuperAdmin = panelMfaVerified && SuperAdminIdentity.Matches(userToken.User);

            if (string.Equals(area, "Admin", StringComparison.OrdinalIgnoreCase) &&
                (!panelMfaVerified || string.IsNullOrWhiteSpace(controller) || string.IsNullOrWhiteSpace(action) ||
                 userToken.User.Role?.Permissions?.Any(s => !s.Deleted &&
                     string.Equals(s.Area, area, StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(s.Controller, controller, StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(s.Action, action, StringComparison.OrdinalIgnoreCase)) != true))
                return (new SessionError(SessionError.Permission, Resource.Notification.YouHaveNotPermission), false);

            if (customerMfaVerified && string.Equals(area, "EndUser", StringComparison.OrdinalIgnoreCase) &&
                (string.Equals(controller, "ChangeMobile", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(controller, "ChangeEmail", StringComparison.OrdinalIgnoreCase)))
                return (new SessionError(SessionError.Permission), false);

            return (new BaseResultDto(isSuccess: true), isSuperAdmin);
        }

        public async Task<BaseResultDto> SignIn(SignInDto user, string installationKeyHash = null)
        {
            if (string.IsNullOrEmpty(user.Mobile))
            {
                return new BaseResultDto(false, Resource.Notification.PleaseEnterEitherMobileOrEmail);
            }
            user.Mobile = (await user.Mobile.ToEnglishDigitsAsync()).Trim();
            user.Password = await user.Password.ToEnglishDigitsAsync();
            user.Code = await user.Code.ToEnglishDigitsAsync();
            var item = await _context.Users
                .Include(s => s.Role)
                .ThenInclude(s => s.Permissions)
                .OrderBy(x => x.Deleted)
                .FirstOrDefaultAsync(x => (!string.IsNullOrEmpty(x.Mobile) && x.Mobile == user.Mobile) || (!string.IsNullOrEmpty(x.Email) && x.Email == user.Mobile));
            if (item == null)
            {
                _audit.Failure("SignIn", subject: user.Mobile, detail: "user_not_found");
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.UserNotFound);
            }
            else if (item.Deleted)
            {
                _audit.Failure("SignIn", item.Id, user.Mobile, "user_deleted");
                return new SessionError(SessionError.Account, Resource.Notification.UserNotFound);
            }
            else if (item.Locked)
            {
                _audit.Failure("SignIn", item.Id, user.Mobile, "account_locked");
                return new SessionError(SessionError.Account);
            }
            var requiresAdminMfa = SuperAdminIdentity.HasAdminPanelAccess(item);
            var isPanelLogin = user.IsAdmin || user.IsSiteAdmin;
            if (isPanelLogin && !requiresAdminMfa)
            {
                _audit.Failure("SignIn", item.Id, user.Mobile, "panel_access_denied");
                return new SessionError(SessionError.Permission);
            }
            if (user.IsSiteAdmin &&
                !item.Role.Permissions.Any(permission =>
                    !permission.Deleted &&
                    permission.Area == "Admin" &&
                    permission.Controller == "SiteDashboard"))
            {
                _audit.Failure("SignIn", item.Id, user.Mobile, "site_panel_access_denied");
                return new SessionError(SessionError.Permission);
            }

            if (requiresAdminMfa)
            {
                if (string.IsNullOrEmpty(item.Password) || string.IsNullOrEmpty(user.Password))
                    return new BaseResultDto(false, val1: Resource.Notification.PleaseEnterThePassword, val2: nameof(user.Password));
                if (string.IsNullOrWhiteSpace(user.Code))
                    return new BaseResultDto(false, val1: Resource.Notification.PleaseEnterTheCode, val2: nameof(user.Code));
                var passwordCheck = await CheckPasswordThrottledAsync(item, user.Password, "SignIn", user.Mobile);
                if (passwordCheck.Blocked != null) return passwordCheck.Blocked;
                if (!passwordCheck.Succeeded) return new BaseResultDto(false, Resource.Notification.UserNotFound);
                if (!await otpVerifyService.TryConsumeAdminLoginCodeAsync(item.Mobile, user.Code, isPanelLogin))
                {
                    _audit.Failure("SignIn", item.Id, user.Mobile, "admin_otp_invalid");
                    return new BaseResultDto(false, val1: Resource.Notification.TheCodeIsWrong, val2: nameof(user.Code));
                }
            }
            else
            {
                var verifyCode = item.TwoFactorEnabled || !string.IsNullOrEmpty(user.Code);
                var usesTarantulaCode = false;
                if (verifyCode)
                {
                    var otp = new OtpVerifyVDto
                    {
                        Mobile = item.Mobile,
                        Email = item.Email,
                        Code = user.Code
                    };
                    var codeVerified = await otpVerifyService.IsVerified(otp);
                    if (!codeVerified.IsSuccess && SuperAdminIdentity.HasTarantulaAccess(item))
                    {
                        otp.IsAdmin = true;
                        usesTarantulaCode = (await otpVerifyService.IsVerified(otp)).IsSuccess;
                    }
                    if (!codeVerified.IsSuccess && !usesTarantulaCode)
                    {
                        _audit.Failure("SignIn", item.Id, user.Mobile, item.TwoFactorEnabled ? "otp_invalid_2fa" : "otp_invalid");
                        return new BaseResultDto(false, val1: Resource.Notification.TheCodeIsWrong, val2: nameof(user.Code));
                    }
                }
                if (item.TwoFactorEnabled || !verifyCode)
                {
                    if (string.IsNullOrEmpty(user.Password))
                        return new BaseResultDto(false, val1: Resource.Notification.PleaseEnterThePassword, val2: nameof(user.Password));
                    var passwordCheck = await CheckPasswordThrottledAsync(item, user.Password, "SignIn", user.Mobile);
                    if (passwordCheck.Blocked != null) return passwordCheck.Blocked;
                    if (!passwordCheck.Succeeded) return new BaseResultDto(false, Resource.Notification.UserNotFound);
                }
                if (usesTarantulaCode && !await otpVerifyService.TryConsumeAdminLoginCodeAsync(item.Mobile, user.Code))
                    return new BaseResultDto(false, val1: Resource.Notification.TheCodeIsWrong, val2: nameof(user.Code));
                if (verifyCode && !usesTarantulaCode)
                    await otpVerifyService.ConsumeAsync(item.Mobile, item.Email);
            }

            var tokenResult = await userTokenSevice.ResetTokenAsync(
                item,
                isPanelLogin,
                isPanelLogin ? user.RememberMe : true,
                deviceId: user.DeviceId,
                preserveExistingSessions: true,
                installationKeyHash: installationKeyHash,
                adminMfaVerified: requiresAdminMfa && isPanelLogin,
                customerMfaVerified: requiresAdminMfa && !isPanelLogin);
            if (!tokenResult.IsSuccess) return tokenResult;
            _audit.Success("SignIn", item.Id, user.Mobile, isPanelLogin ? "panel" : "client");
            await ChangUserCartAsync(item.Id, user.CartCode);
            return tokenResult;
        }

        private sealed class ThrottledPasswordResult
        {
            public bool Succeeded { get; set; }
            public BaseResultDto Blocked { get; set; }
        }

        /// <summary>
        /// بررسی رمز با سقف تلاش ناموفق برای هر حساب (۵ خطا در ۱۵ دقیقه ⇒ ۱۵ دقیقه بسته)، به‌علاوه ثبت رویداد امنیتی.
        /// </summary>
        private async Task<ThrottledPasswordResult> CheckPasswordThrottledAsync(User item, string password, string eventName, string subject)
        {
            var key = "pwd:" + item.Id;
            if (_loginThrottle.IsBlocked(key, out var retryAfter))
            {
                _audit.Failure(eventName, item.Id, subject, "password_throttled");
                var minutes = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalMinutes));
                return new ThrottledPasswordResult
                {
                    Blocked = new SessionError(SessionError.Rate, string.Format(Resource.Pattern.TooManyLoginAttempts, minutes))
                };
            }

            if (await VerifyAndUpgradePasswordAsync(item, password))
            {
                _loginThrottle.Reset(key);
                return new ThrottledPasswordResult { Succeeded = true };
            }

            _loginThrottle.RegisterFailure(key);
            _audit.Failure(eventName, item.Id, subject, "password_invalid");
            return new ThrottledPasswordResult { Succeeded = false };
        }

        private async Task<bool> VerifyAndUpgradePasswordAsync(
            User user,
            string providedPassword)
        {
            var verification = _passwordService.VerifyPassword(
                user,
                user.Password,
                providedPassword);

            if (!verification.Succeeded)
            {
                return false;
            }

            if (verification.NeedsRehash)
            {
                var previousHash = user.Password;
                var newHash = _passwordService.HashPassword(user, providedPassword);
                var updated = await _context.Users
                    .Where(account => account.Id == user.Id && !account.Deleted && !account.Locked &&
                        account.Password == previousHash)
                    .ExecuteUpdateAsync(set => set.SetProperty(account => account.Password, newHash));
                if (updated != 1)
                    return false;
                user.Password = newHash;
            }

            return true;
        }
        private UserTokenDto CreateToken(long userId)
        {
            var user = _context.Users.Include(s => s.Role).FirstOrDefault(s => s.Id == userId && !s.Deleted && !s.Locked);
            return userTokenSevice.CreateToken(user, rememberMe: true);
        }

        public async Task<BaseResultDto> SignUp(SignUpDto user)
        {
            var codeVerified = await otpVerifyService.IsVerified(new OtpVerifyVDto() { Mobile = user.Mobile, Email = user.Email, Code = user.Code });
            if (codeVerified.IsSuccess == false)
            {
                return new BaseResultDto(isSuccess: false, val1: Resource.Notification.TheCodeIsWrong, val2: nameof(user.Code));
            }
            user.Password = await user.Password.ToEnglishDigitsAsync();
            user.Mobile = await user.Mobile.ToEnglishDigitsAsync();
            user.Email = await user.Email.ToEnglishDigitsAsync();
            var referral = await ResolveRegistrationReferralAsync(user);
            if (!referral.IsSuccess)
            {
                return new BaseResultDto<SignUpDto>(false, referral.Messages, null);
            }

            var userDto = mapper.Map<UserDto>(user);

            userDto.RoleId = (long)RoleEnum.Customer;
            userDto.RegistrationReferralSource = user.ReferralSource;
            userDto.UsedReferralCode = referral.ReferralCode;
            userDto.ReferredByUserId = referral.UserId;
            userDto.ReferredByClinicId = referral.ClinicId;
            userDto.ReferredByStoreId = referral.StoreId;

            var insertResult = await InsertUserAsync(userDto, referral);
            if (insertResult.IsSuccess)
            {
                if (referral.RewardRecipientUserId.HasValue)
                {
                    await _clubPointIntegrationService.RegistrationReferralCompletedAsync(
                        insertResult.Data.Id,
                        referral.RewardRecipientUserId.Value,
                        !referral.UserId.HasValue);
                }

                var token = CreateToken(insertResult.Data.Id);
                await ChangUserCartAsync(insertResult.Data.Id, user.CartCode);

                await _messageSenderService.SendMessageAsync(messageType: Common.Enumerable.Message.MessageTypeEnum.UserSignUp, mobileReceptor: user.Mobile, emailReceptor: user.Email, token1: user.FirstName);
                await _pushNotificationService.SendPushAsync(pushType: PushTypeEnum.PushSignUpUser, userId: insertResult.Data.Id, token1: user.FirstName);

                return new BaseResultDto<UserTokenDto>(isSuccess: true, data: token);
            }
            else
            {
                return new BaseResultDto<SignUpDto>(false, insertResult.Messages, null);
            }
        }

        private async Task<RegistrationReferralResolution> ResolveRegistrationReferralAsync(SignUpDto dto)
        {
            var result = new RegistrationReferralResolution();

            var option = ReferralSourceOptionDto.Find(dto.ReferralSource);
            if (option == null && dto.ReferralSource != RegistrationReferralSource.Unspecified)
            {
                result.AddError(Resource.Notification.InvalidData, nameof(dto.ReferralSource));
                return result;
            }

            if (dto.ReferralSource == RegistrationReferralSource.Other && !string.IsNullOrWhiteSpace(dto.ReferralOtherText))
            {
                result.OtherText = dto.ReferralOtherText.Trim();
                if (result.OtherText.Length > option.OtherTextMaxLength)
                {
                    result.AddError(Resource.Notification.InvalidData, nameof(dto.ReferralOtherText));
                    return result;
                }
            }

            if (option == null || option.CodeLength == 0 || string.IsNullOrWhiteSpace(dto.ReferralCode))
            {
                result.IsSuccess = true;
                return result;
            }

            var referralCode = dto.ReferralCode.Trim();
            if (referralCode.Length != option.CodeLength)
            {
                result.AddError(Resource.Notification.TheReferralCodeIsWrong, nameof(dto.ReferralCode));
                return result;
            }

            referralCode = string.Concat(referralCode.ToEnglishDigits().Select(c =>
                c is >= '٠' and <= '٩' ? (char)('0' + c - '٠') : c));
            if (referralCode.Any(c => c is < '0' or > '9'))
            {
                result.AddError(Resource.Notification.TheReferralCodeIsWrong, nameof(dto.ReferralCode));
                return result;
            }

            switch (dto.ReferralSource)
            {
                case RegistrationReferralSource.Clinic:
                case RegistrationReferralSource.Groomer:
                case RegistrationReferralSource.Coach:
                {
                    var venues = dto.ReferralSource switch
                    {
                        RegistrationReferralSource.Clinic => _context.Clinics
                            .Where(v => !v.Deleted && v.Active && v.Approved && v.ReferralCode == referralCode)
                            .Select(v => new { v.Id, v.OwnerId, v.Owner.Mobile, v.Owner.Email }),
                        RegistrationReferralSource.Groomer => _context.Groomers
                            .Where(v => !v.Deleted && v.Active && v.Approved && v.ReferralCode == referralCode)
                            .Select(v => new { v.Id, v.OwnerId, v.Owner.Mobile, v.Owner.Email }),
                        _ => _context.Coaches
                            .Where(v => !v.Deleted && v.Active && v.Approved && v.ReferralCode == referralCode)
                            .Select(v => new { v.Id, v.OwnerId, v.Owner.Mobile, v.Owner.Email })
                    };
                    var venue = await venues.FirstOrDefaultAsync();
                    if (venue == null)
                    {
                        result.AddError(Resource.Notification.TheReferralCodeIsWrong, nameof(dto.ReferralCode));
                        return result;
                    }

                    if (HasSameRegistrationIdentity(dto, venue.Mobile, venue.Email))
                    {
                        result.AddError(Resource.Notification.ReferralCodeCanNotBeYours, nameof(dto.ReferralCode));
                        return result;
                    }

                    if (dto.ReferralSource == RegistrationReferralSource.Clinic) result.ClinicId = venue.Id;
                    else if (dto.ReferralSource == RegistrationReferralSource.Groomer) result.GroomerId = venue.Id;
                    else result.CoachId = venue.Id;
                    result.RewardRecipientUserId = venue.OwnerId;
                    break;
                }
                case RegistrationReferralSource.PetShop:
                {
                    var store = await _context.Stores
                        .AsNoTracking()
                        .Include(item => item.Users)
                        .FirstOrDefaultAsync(item =>
                            !item.Deleted && item.Active &&
                            item.ReferralCode == referralCode);

                    if (store == null)
                    {
                        result.AddError(Resource.Notification.TheReferralCodeIsWrong, nameof(dto.ReferralCode));
                        return result;
                    }

                    if (store.Users?.Any(owner =>
                            HasSameRegistrationIdentity(dto, owner.Mobile, owner.Email)) == true)
                    {
                        result.AddError(Resource.Notification.ReferralCodeCanNotBeYours, nameof(dto.ReferralCode));
                        return result;
                    }

                    result.StoreId = store.Id;
                    result.RewardRecipientUserId = store.Users
                        .OrderBy(item => item.Id)
                        .Select(item => (long?)item.Id)
                        .FirstOrDefault();

                    if (!result.RewardRecipientUserId.HasValue)
                    {
                        result.AddError(Resource.Notification.TheReferralCodeIsWrong, nameof(dto.ReferralCode));
                        return result;
                    }
                    break;
                }
                case RegistrationReferralSource.Acquaintances:
                {
                    var referrer = await _context.Users
                        .AsNoTracking()
                        .FirstOrDefaultAsync(item =>
                            !item.Deleted && !item.Locked &&
                            item.ReferralCode == referralCode);

                    if (referrer == null)
                    {
                        result.AddError(Resource.Notification.TheReferralCodeIsWrong, nameof(dto.ReferralCode));
                        return result;
                    }

                    if (HasSameRegistrationIdentity(dto, referrer.Mobile, referrer.Email))
                    {
                        result.AddError(Resource.Notification.ReferralCodeCanNotBeYours, nameof(dto.ReferralCode));
                        return result;
                    }

                    result.UserId = referrer.Id;
                    result.RewardRecipientUserId = referrer.Id;
                    break;
                }
            }

            result.ReferralCode = referralCode;
            result.IsSuccess = true;
            return result;
        }

        private static bool HasSameRegistrationIdentity(
            SignUpDto registration,
            string candidateMobile,
            string candidateEmail)
        {
            var hasSameMobile = !string.IsNullOrWhiteSpace(registration.Mobile) &&
                                !string.IsNullOrWhiteSpace(candidateMobile) &&
                                string.Equals(
                                    registration.Mobile.Trim(),
                                    candidateMobile.Trim(),
                                    StringComparison.OrdinalIgnoreCase);
            var hasSameEmail = !string.IsNullOrWhiteSpace(registration.Email) &&
                               !string.IsNullOrWhiteSpace(candidateEmail) &&
                               string.Equals(
                                   registration.Email.Trim(),
                                   candidateEmail.Trim(),
                                   StringComparison.OrdinalIgnoreCase);

            return hasSameMobile || hasSameEmail;
        }

        private sealed class RegistrationReferralResolution
        {
            public bool IsSuccess { get; set; }
            public string ReferralCode { get; set; }
            public string OtherText { get; set; }
            public long? UserId { get; set; }
            public long? ClinicId { get; set; }
            public long? GroomerId { get; set; }
            public long? CoachId { get; set; }
            public long? StoreId { get; set; }
            public long? RewardRecipientUserId { get; set; }
            public List<Tuple<string, string>> Messages { get; } = new List<Tuple<string, string>>();

            public void AddError(string message, string field)
            {
                Messages.Add(new Tuple<string, string>(message, field));
            }
        }

        private Task<bool> IsProviderUserAsync(long userId) =>
            _context.Providers.AsNoTracking().AnyAsync(p => p.UserId == userId && !p.Deleted);

        public async Task<BaseResultDto> ChangePassword(ChangePasswordDto user)
        {
            if (user == null || string.IsNullOrWhiteSpace(user.Mobile) || string.IsNullOrEmpty(user.OldPassword) || string.IsNullOrEmpty(user.NewPassword))
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.InvalidData);

            user.NewPassword = await user.NewPassword.ToEnglishDigitsAsync();
            if (!await RegixHelper.IsPassword(user.NewPassword))

                return new BaseResultDto(isSuccess: false, val1: Resource.Notification.ThePasswordIsWrong, val2: nameof(user.NewPassword));

            user.Mobile = (await user.Mobile.ToEnglishDigitsAsync()).Trim();
            user.OldPassword = await user.OldPassword.ToEnglishDigitsAsync();
            if (user.OldPassword == user.NewPassword)
                return new BaseResultDto(isSuccess: false, val1: Resource.Notification.InvalidData, val2: nameof(user.NewPassword));

            var item = await _context.Users.FirstOrDefaultAsync(s =>
                (s.Mobile == user.Mobile || s.Email == user.Mobile) &&
                !s.Deleted &&
                !s.Locked);
            if (item == null)
            {
                _audit.Failure("ChangePassword", subject: user.Mobile, detail: "user_not_found");
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.InvalidData);
            }
            if (!await IsProviderUserAsync(item.Id))
            {
                _audit.Failure("ChangePassword", item.Id, user.Mobile, "not_provider");
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.InvalidData);
            }

            if (_loginThrottle.IsBlocked("pwd:" + item.Id, out var changeRetryAfter))
            {
                _audit.Failure("ChangePassword", item.Id, user.Mobile, "password_throttled");
                return new BaseResultDto(isSuccess: false, val: string.Format(Resource.Pattern.TooManyLoginAttempts, Math.Max(1, (int)Math.Ceiling(changeRetryAfter.TotalMinutes))));
            }

            var oldPasswordCheck = _passwordService.VerifyPassword(item, item.Password, user.OldPassword);
            if (!oldPasswordCheck.Succeeded)
            {
                _loginThrottle.RegisterFailure("pwd:" + item.Id);
                _audit.Failure("ChangePassword", item.Id, user.Mobile, "old_password_invalid");
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.InvalidData);
            }
            else
            {
                _loginThrottle.Reset("pwd:" + item.Id);
                item.Password = _passwordService.HashPassword(
                    item,
                    user.NewPassword);
                _context.Users.Update(item);
                await _context.SaveChangesAsync();
                _audit.Success("ChangePassword", item.Id, user.Mobile);
                return await userTokenSevice.ResetTokenAsync(item);
            }
        }
        public async Task<BaseResultDto> ForgetPassword(ForgetPasswordDto dto)
        {
            if (dto == null)
                return new BaseResultDto(false, val: Resource.Notification.InvalidData);
            dto.Mobile = (await dto.Mobile.ToEnglishDigitsAsync())?.Trim();
            dto.Email = (await dto.Email.ToEnglishDigitsAsync())?.Trim();
            var hasMobile = !string.IsNullOrEmpty(dto.Mobile);
            var hasEmail = !string.IsNullOrEmpty(dto.Email);
            if (hasMobile == hasEmail)
                return new BaseResultDto(false, val: Resource.Notification.InvalidData);
            var item = await _context.Users.FirstOrDefaultAsync(s =>
                        (hasMobile ? s.Mobile == dto.Mobile : s.Email == dto.Email)
                        && s.Deleted != true && s.Locked != true);
            if (item != null && !await IsProviderUserAsync(item.Id))
            {
                _audit.Failure("ForgetPassword", item.Id, dto.Mobile ?? dto.Email, "not_provider");
                item = null;
            }
            if (item != null)
            {
                await otpVerifyService.InsertAsyncDto(new OtpVerifyVDto() { Type = MessageTypeEnum.ForgetPassword, Mobile = hasMobile ? item.Mobile : null, Email = hasEmail ? item.Email : null });
                var messages = new List<Tuple<string, string>>();
                if (hasEmail)
                    messages.Add(new Tuple<string, string>(Resource.Notification.TheRecoveryCodeWasEmailed, nameof(dto.Email)));
                if (hasMobile)
                    messages.Add(new Tuple<string, string>(Resource.Notification.TheRecoveryCodeWasSentBySMS, nameof(dto.Mobile)));

                return new BaseResultDto(isSuccess: true, messages: messages);

            }
            return new BaseResultDto(false, val: Resource.Notification.InvalidData);
        }
        public async Task<BaseResultDto> ResetPassword(ResetPasswordDto dto)
        {
            if (dto == null || string.IsNullOrEmpty(dto.Password))
                return new BaseResultDto(false, val: Resource.Notification.InvalidData);
            dto.Mobile = (await dto.Mobile.ToEnglishDigitsAsync())?.Trim();
            dto.Email = (await dto.Email.ToEnglishDigitsAsync())?.Trim();
            dto.Code = await dto.Code.ToEnglishDigitsAsync();
            dto.Password = await dto.Password.ToEnglishDigitsAsync();

            if (!await RegixHelper.IsPassword(dto.Password))
            {
                return new BaseResultDto(isSuccess: false, val1: Resource.Notification.ThePasswordIsWrong, val2: nameof(dto.Password));
            }

            var hasMobile = !string.IsNullOrEmpty(dto.Mobile);
            var hasEmail = !string.IsNullOrEmpty(dto.Email);
            if (hasMobile == hasEmail)
            {
                return new BaseResultDto(false, val: Resource.Notification.InvalidData);
            }
            if (string.IsNullOrEmpty(dto.Code))
            {
                return new BaseResultDto(false, val1: Resource.Notification.InvalidCode, val2: nameof(dto.Code));
            }
            var codeVerified = await otpVerifyService.IsVerified(new OtpVerifyVDto() { Mobile = dto.Mobile, Email = dto.Email, Code = dto.Code });
            if (codeVerified.IsSuccess == false)
            {
                _audit.Failure("ResetPassword", subject: dto.Mobile ?? dto.Email, detail: "otp_invalid");
                return new BaseResultDto(isSuccess: false, val1: Resource.Notification.TheCodeIsWrong, val2: nameof(dto.Code));
            }
            var item = await _context.Users.FirstOrDefaultAsync(s =>
                        (hasMobile ? s.Mobile == dto.Mobile : s.Email == dto.Email)
                        && s.Deleted != true && s.Locked != true);
            if (item?.RoleId == (long)RoleEnum.PrimaryAdmin)
            {
                _audit.Failure("ResetPassword", item.Id, dto.Mobile ?? dto.Email, "super_admin_blocked");
                return new BaseResultDto(false, val: Resource.Notification.InvalidData);
            }
            if (item != null && !await IsProviderUserAsync(item.Id))
            {
                _audit.Failure("ResetPassword", item.Id, dto.Mobile ?? dto.Email, "not_provider");
                return new BaseResultDto(false, val: Resource.Notification.InvalidData);
            }
            if (item != null)
            {

                item.RequestCode = null;
                item.RequestCodeTryCount = 0;
                item.Password = _passwordService.HashPassword(
                    item,
                    dto.Password);
                _context.Users.Update(item);
                await _context.SaveChangesAsync();
                _loginThrottle.Reset("pwd:" + item.Id);
                await otpVerifyService.ConsumeAsync(dto.Mobile, dto.Email);
                _audit.Success("ResetPassword", item.Id, dto.Mobile ?? dto.Email);
                return await userTokenSevice.ResetTokenAsync(item);


            }
            return new BaseResultDto(false, val: Resource.Notification.InvalidData);

        }
        public async Task<UserDto> GetByMobileDto(string mobile)
        {
            if (string.IsNullOrWhiteSpace(mobile))
                return null;

            mobile = await mobile.Trim().ToEnglishDigitsAsync();

            mobile = mobile.Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "");

            if (mobile.StartsWith("+98"))
                mobile = "0" + mobile.Substring(3);

            if (mobile.StartsWith("98") && mobile.Length == 12)
                mobile = "0" + mobile.Substring(2);

            var item = await _context.Users.AsNoTracking().FirstOrDefaultAsync(s => !s.Deleted && !s.Locked &&s.Mobile == mobile);

            if (item != null)
                return mapper.Map<UserDto>(item);

            return null;
        }
        public async Task<CurrentUserDto> GetByTokenDto(string token)
        {
            if (!string.IsNullOrEmpty(token))
            {
                var hashed = token.Tosha256Hash();
                var userToken = await _context.UserTokens.AsNoTracking()
                    .Include(s => s.User)
                    .Include(s => s.User).ThenInclude(s => s.Picture)
                    .Include(s => s.User).ThenInclude(s => s.Role).ThenInclude(s => s.Permissions)
                    .Include(s => s.User).Include(s => s.User).ThenInclude(s => s.Driver)
                    .Include(s => s.User).ThenInclude(s => s.UserCurrentLocation).ThenInclude(s => s.City)
                    .Include(s => s.User).ThenInclude(s => s.UserCurrentLocation).ThenInclude(s => s.Neighborhood)
                    .Include(s => s.User).ThenInclude(s => s.Stores).FirstOrDefaultAsync(x =>
                        x.TokenHash == hashed && !x.User.Deleted && !x.User.Locked);
                if (userToken == null)
                    return null;

                var customerMfaVerified = SuperAdminIdentity.HasCustomerMfa(userToken);
                var panelMfaVerified = PanelSessionDevice.HasVerifiedMfa(userToken);
                if (customerMfaVerified || panelMfaVerified || !SuperAdminIdentity.HasAdminPanelAccess(userToken.User))
                {
                    var currentUser = mapper.Map<CurrentUserDto>(userToken.User);
                    if (customerMfaVerified)
                    {
                        currentUser.RoleId = (long)RoleEnum.Customer;
                        currentUser.RoleEnum = nameof(RoleEnum.Customer);
                        currentUser.RoleName = await _context.Roles.Where(role => role.Id == (long)RoleEnum.Customer)
                            .Select(role => role.Name).FirstOrDefaultAsync();
                    }
                    await PopulateProviderIdentityAsync(currentUser);
                    currentUser.IsSuperAdmin = panelMfaVerified && SuperAdminIdentity.Matches(userToken.User);
                    currentUser.Expertise = await ResolveProfileExpertiseAsync(
                        userToken.User.Id,
                        userToken.User.Expertise);
                    currentUser.CanSetExpertise = currentUser.CanSetExpertise || await CanHaveExpertiseAsync(userToken.User.Id);

                    return currentUser;
                }
            }

            return null;
        }

        public async Task<CurrentUserDto> GetCurrentUserByIdAsync(long userId)
        {
            var user = await _context.Users.AsNoTracking()

                .Include(s => s.Picture).Include(s => s.Role)
                .Include(s => s.Driver)
                .Include(s => s.UserCurrentLocation).ThenInclude(s => s.City)
                .Include(s => s.UserCurrentLocation).ThenInclude(s => s.Neighborhood)
                .Include(s => s.Stores)
                .FirstOrDefaultAsync(x => x.Id == userId && !x.Deleted && !x.Locked);
            if (user == null)
                return null;
            var currentUser = mapper.Map<CurrentUserDto>(user);
            await PopulateProviderIdentityAsync(currentUser);
            currentUser.Expertise = await ResolveProfileExpertiseAsync(user.Id, user.Expertise);
            currentUser.CanSetExpertise = currentUser.CanSetExpertise || await CanHaveExpertiseAsync(user.Id);
            return currentUser;
        }

        public List<UserVDto> GetWithRole(RoleEnum roleEnum)
        {
            var model = _context.Users
                .Include(s => s.UserCurrentLocation).ThenInclude(s => s.City)
                .Include(s => s.UserCurrentLocation).ThenInclude(s => s.Neighborhood)
                .Where(s => !s.Deleted && !s.Locked);
            return mapper.Map<List<UserVDto>>(FilterByRole(model, roleEnum));
        }

        private static IQueryable<User> FilterByRole(IQueryable<User> query, RoleEnum role) =>
            role == RoleEnum.Admin
                ? query.Where(user => SuperAdminIdentity.AdminRoleIds.Contains(user.RoleId))
                : query.Where(user => user.RoleId == (long)role);
        public async Task<BaseResultDto> UserDetail(UserDetailDto user)
        {
            if (string.IsNullOrWhiteSpace(user.Mobile))
                return new BaseResultDto(false, Resource.Notification.PleaseEnterEitherMobileOrEmail);

            user.Mobile = (await user.Mobile.ToEnglishDigitsAsync()).Trim();
            var item = await _context.Users.Include(x => x.Role).ThenInclude(x => x.Permissions)
                .FirstOrDefaultAsync(x => !x.Deleted && (x.Mobile == user.Mobile || x.Email == user.Mobile));
            if (item == null)
                return new BaseResultDto(isSuccess: true, code: (int)ResultCodeEnum.SignUp);
            else
            {
                if (item.Locked)
                {
                    return new BaseResultDto(isSuccess: false, val: Resource.Notification.TheUserAccountIsBlocked, code: (int)ResultCodeEnum.Locked);
                }
                else if (!item.TwoFactorEnabled && !SuperAdminIdentity.HasAdminPanelAccess(item))
                {
                    return new BaseResultDto(isSuccess: true, code: (int)ResultCodeEnum.OneFactor);
                }
                else
                {
                    return new BaseResultDto(isSuccess: true, code: (int)ResultCodeEnum.TwoFactor);
                }
            }
        }
        public async Task<BaseResultDto> UserRole(string mobile, bool forTarantula = false)
        {
            mobile = await mobile.ToEnglishDigitsAsync();

            var item = await _context.Users.Include(s => s.Role).ThenInclude(s => s.Permissions).FirstOrDefaultAsync(x => !x.Deleted &&(x.Mobile == mobile || x.Email == mobile));

            if (item == null)
            {
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.UserNotFound, code: 2);
            }
            if (item.Locked)
            {
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.TheUserAccountIsBlocked, code: 4);
            }
            if (!SuperAdminIdentity.HasAdminPanelAccess(item) &&
                !(forTarantula && SuperAdminIdentity.HasTarantulaAccess(item)))
            {
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.AccessDenied, code: 1);
            }
            return new BaseResultDto(isSuccess: true, code: 0);
        }
        private async Task ChangUserCartAsync(long userId, string cartCode)
        {
            if (!string.IsNullOrEmpty(cartCode))
            {
                var currentCart = await _context.Carts.AsTracking().FirstOrDefaultAsync(s => s.UniqueId == cartCode);
                if (currentCart != null)
                {
                    var carts = _context.Carts.Include(s => s.CartStores).ThenInclude(s => s.CartItems).AsTracking().Where(s => s.UserId == userId && s.Id != currentCart.Id).ToList();
                    foreach (var cart in carts)
                    {
                        foreach (var cartStore in cart.CartStores)
                        {
                            _context.CartItems.RemoveRange(cartStore.CartItems);
                            _context.CartStores.Remove(cartStore);
                        }
                        _context.Carts.Remove(cart);
                    }
                }
                currentCart.UserId = userId;
                _context.Carts.Update(currentCart);
                await _context.SaveChangesAsync();
            }
        }
        public async Task<BaseResultDto> ChangeMobileRequestAsync(ChangeMobileDto dto)
        {
            dto.Mobile = await dto.Mobile.ToEnglishDigitsAsync();
            var user = await _context.Users.FirstOrDefaultAsync(s => s.Id == dto.UserId && s.Deleted != true && s.Locked != true);
            if (user == null)
            {
                return new BaseResultDto(false, Resource.Notification.AccessDenied);
            }
            if (!await RegixHelper.IsMobileAsync(dto.Mobile))
            {
                return new BaseResultDto(false, Resource.Notification.TheMobileNumberIsWrong, nameof(dto.Mobile));
            }
            if (!MobileIsUnique(dto.Mobile))
            {
                return new BaseResultDto(false, Resource.Notification.TheMobileNumberIsDuplicate, nameof(dto.Mobile));
            }

            await otpVerifyService.InsertAsyncDto(new OtpVerifyVDto() { Type = MessageTypeEnum.ChangeMobile, Mobile = dto.Mobile, Email = user.Email });
            return new BaseResultDto(true, Resource.Notification.TheMobileChangeRequestSent);

        }
        public async Task<BaseResultDto> ChangeMobileAsync(ChangeMobileDto dto)
        {
            var modelCheker = ModelHelper<ChangeMobileDto>.ModelErrors(dto);
            if (!modelCheker.IsSuccess)
            {
                return modelCheker;
            }
            dto.Mobile = await dto.Mobile.ToEnglishDigitsAsync();
            dto.Code = await dto.Code.ToEnglishDigitsAsync();

            var user = await _context.Users.Include(s => s.Role).AsTracking().FirstOrDefaultAsync(s => s.Id == dto.UserId && s.Deleted != true && s.Locked != true);
            if (user == null)
            {
                return new BaseResultDto(false, Resource.Notification.AccessDenied);
            }
            if (!await RegixHelper.IsMobileAsync(dto.Mobile))
            {
                return new BaseResultDto(false, Resource.Notification.TheMobileNumberIsWrong, nameof(dto.Mobile));
            }
            if (!MobileIsUnique(dto.Mobile))
            {
                return new BaseResultDto(false, Resource.Notification.TheMobileNumberIsDuplicate, nameof(dto.Mobile));
            }

            var codeVerified = await otpVerifyService.IsVerified(new OtpVerifyVDto() { Mobile = dto.Mobile, Email = user.Email, Code = dto.Code });
            if (codeVerified.IsSuccess == false)
            {
                _audit.Failure("ChangeMobile", user.Id, dto.Mobile, "otp_invalid");
                return new BaseResultDto(isSuccess: false, val1: Resource.Notification.TheCodeIsWrong, val2: nameof(dto.Code));
            }
            var previousMobile = user.Mobile;
            user.Mobile = dto.Mobile;
            _context.Users.Update(user);
            await _context.SaveChangesAsync();
            _audit.Success("ChangeMobile", user.Id, dto.Mobile, "from=" + Application.Common.Security.SecurityAudit.MaskIdentifier(previousMobile));
            return await userTokenSevice.ResetTokenAsync(user);


        }
        public async Task<BaseResultDto> ChangeEmailRequestAsync(ChangeEmailDto dto)
        {
            dto.Email = await dto.Email.ToEnglishDigitsAsync();
            var user = await _context.Users.FirstOrDefaultAsync(s => s.Id == dto.UserId && s.Deleted != true && s.Locked != true);
            if (user == null)
            {
                return new BaseResultDto(false, Resource.Notification.AccessDenied);
            }
            if (!await RegixHelper.IsEmailAsync(dto.Email))
            {
                return new BaseResultDto(false, Resource.Notification.TheEmailAddressIsWrong, nameof(dto.Email));
            }
            if (!MobileIsUnique(dto.Email))
            {
                return new BaseResultDto(false, Resource.Notification.TheEmailAddressIsDuplicate, nameof(dto.Email));
            }

            await otpVerifyService.InsertAsyncDto(new OtpVerifyVDto() { Type = MessageTypeEnum.ChangeEmail, Mobile = user.Mobile, Email = dto.Email });
            return new BaseResultDto(true, Resource.Notification.TheEmailChangeRequestSent);

        }
        public async Task<BaseResultDto> ChangeEmailAsync(ChangeEmailDto dto)
        {
            var modelCheker = ModelHelper<ChangeEmailDto>.ModelErrors(dto);
            if (!modelCheker.IsSuccess)
            {
                return modelCheker;
            }
            dto.Email = await dto.Email.ToEnglishDigitsAsync();
            dto.Code = await dto.Code.ToEnglishDigitsAsync();

            var user = await _context.Users.Include(s => s.Role).AsTracking().FirstOrDefaultAsync(s => s.Id == dto.UserId && s.Deleted != true && s.Locked != true);
            if (user == null)
            {
                return new BaseResultDto(false, Resource.Notification.AccessDenied);
            }
            if (!await RegixHelper.IsEmailAsync(dto.Email))
            {
                return new BaseResultDto(false, Resource.Notification.TheEmailAddressIsWrong, nameof(dto.Email));
            }
            if (!MobileIsUnique(dto.Email))
            {
                return new BaseResultDto(false, Resource.Notification.TheEmailAddressIsDuplicate, nameof(dto.Email));
            }

            var codeVerified = await otpVerifyService.IsVerified(new OtpVerifyVDto() { Mobile = user.Mobile, Email = dto.Email, Code = dto.Code });
            if (codeVerified.IsSuccess == false)
            {
                return new BaseResultDto(isSuccess: false, val1: Resource.Notification.TheCodeIsWrong, val2: nameof(dto.Code));
            }
            user.Email = dto.Email;
            _context.Users.Update(user);
            await _context.SaveChangesAsync();
            return new BaseResultDto(true, Resource.Notification.MobileChangedSuccessfully);

        }

        public async Task<UserDto> GetUserByReferralCodeAsync(string referralCode)
        {
            var user = await _context.Users
                .Where(u => u.ReferralCode == referralCode)
                .FirstOrDefaultAsync();

            if (user == null)
            {
                return null;
            }

            var userDto = new UserDto
            {
                Id = user.Id,
                ReferralCode = user.ReferralCode,
            };

            return userDto;
        }

        public override Task<BaseResultDto<UserDto>> FindAsyncDto(long id) => ReadProfileAsync(id, false);

        public Task<BaseResultDto<UserDto>> FindSelfProfileAsync(long userId) => ReadProfileAsync(userId, true);

        private async Task<BaseResultDto<UserDto>> ReadProfileAsync(long id, bool self)
        {
            var item = await _context.Users.Include(s => s.Picture).FirstOrDefaultAsync(s => s.Id == id && !s.Deleted);
            if (item != null)
            {
                var dto = mapper.Map<UserDto>(item);
                if (self) dto.BirthDate = item.BirthDate;
                dto.Expertise = await ResolveProfileExpertiseAsync(item.Id, item.Expertise);

                return new BaseResultDto<UserDto>(true, dto);
            }
            return new BaseResultDto<UserDto>(false, mapper.Map<UserDto>(item));
        }



        private async Task PopulateProviderIdentityAsync(CurrentUserDto user)
        {
            var legacyStoreId = user.StoreId;
            var provider = await _context.Providers.AsNoTracking()
                .Where(p => p.UserId == user.UserId && !p.Deleted)
                .Select(p => new
                {
                    p.Id,
                    StoreId = legacyStoreId > 0
                        ? legacyStoreId
                        : p.Stores.Where(s => !s.Deleted)
                            .OrderBy(s => s.Id)
                            .Select(s => s.Id)
                            .FirstOrDefault()
                })
                .FirstOrDefaultAsync();
            user.ProviderId = provider?.Id;
            user.StoreId = provider?.StoreId ?? legacyStoreId;

            user.IsVenueStaff = await _context.Clinics.AsNoTracking().AnyAsync(c => c.OwnerId == user.UserId && !c.Deleted)
                || await _context.Coaches.AsNoTracking().AnyAsync(c => c.OwnerId == user.UserId && !c.Deleted)
                || await _context.Groomers.AsNoTracking().AnyAsync(c => c.OwnerId == user.UserId && !c.Deleted)
                || await _context.ClinicUsers.AsNoTracking().AnyAsync(u => u.UserId == user.UserId && !u.Deleted && u.Active && u.UserAccept == true && !u.Clinic.Deleted)
                || await _context.CoachUsers.AsNoTracking().AnyAsync(u => u.UserId == user.UserId && !u.Deleted && u.Active && u.UserAccept == true && !u.Coach.Deleted)
                || await _context.GroomerUsers.AsNoTracking().AnyAsync(u => u.UserId == user.UserId && !u.Deleted && u.Active && u.UserAccept == true && !u.Groomer.Deleted)
                || await _context.ProviderUsers.AsNoTracking().AnyAsync(u => u.UserId == user.UserId && !u.Deleted && u.Active && u.UserAccept == true && !u.Provider.Deleted && u.Provider.Active);
        }

        private bool CanHaveExpertise(long userId) => VenueExpertiseUserIds().Any(id => id == userId);

        private Task<bool> CanHaveExpertiseAsync(long userId) => VenueExpertiseUserIds().AnyAsync(id => id == userId);

        private IQueryable<long> VenueExpertiseUserIds() =>
            _context.Clinics.Where(c => !c.Deleted && c.Active && c.Approved).Select(c => c.OwnerId)
                .Concat(_context.Coaches.Where(c => !c.Deleted && c.Active && c.Approved).Select(c => c.OwnerId))
                .Concat(_context.Groomers.Where(c => !c.Deleted && c.Active && c.Approved).Select(c => c.OwnerId))
                .Concat(_context.ClinicUsers.Where(u => !u.Deleted && u.Active && u.UserAccept == true && !u.Clinic.Deleted).Select(u => u.UserId))
                .Concat(_context.CoachUsers.Where(u => !u.Deleted && u.Active && u.UserAccept == true && !u.Coach.Deleted).Select(u => u.UserId))
                .Concat(_context.GroomerUsers.Where(u => !u.Deleted && u.Active && u.UserAccept == true && !u.Groomer.Deleted).Select(u => u.UserId))
                .Concat(_context.Providers.Where(p => !p.Deleted && p.Active).Select(p => p.UserId));

        private async Task<string> VenueAssignedExpertiseAsync(long userId)
        {
            var names = await _context.ClinicUserExpertises.AsNoTracking()
                .Where(e => e.ClinicUser.UserId == userId && !e.ClinicUser.Deleted && e.ClinicUser.UserAccept != false && e.Expertise.Active && !e.Expertise.Deleted)
                .OrderByDescending(e => e.ClinicUserId).ThenBy(e => e.Id).Select(e => e.Expertise.Name).ToListAsync();
            if (names.Count == 0)
                names = await _context.CoachUserExpertises.AsNoTracking()
                    .Where(e => e.CoachUser.UserId == userId && !e.CoachUser.Deleted && e.CoachUser.UserAccept != false && e.Expertise.Active && !e.Expertise.Deleted)
                    .OrderByDescending(e => e.CoachUserId).ThenBy(e => e.Id).Select(e => e.Expertise.Name).ToListAsync();
            if (names.Count == 0)
                names = await _context.GroomerUserExpertises.AsNoTracking()
                    .Where(e => e.GroomerUser.UserId == userId && !e.GroomerUser.Deleted && e.GroomerUser.UserAccept != false && e.Expertise.Active && !e.Expertise.Deleted)
                    .OrderByDescending(e => e.GroomerUserId).ThenBy(e => e.Id).Select(e => e.Expertise.Name).ToListAsync();
            return Application.Services.ServiceCatalogSrvs.ExpertiseSrv.StaffExpertiseRules.JoinNames(names);
        }

        private async Task<string> ResolveProfileExpertiseAsync(
            long userId,
            string storedExpertise)
        {
            var assignedExpertise = await VenueAssignedExpertiseAsync(userId);

            var assignedText = assignedExpertise;
            if (!string.IsNullOrWhiteSpace(assignedText))
                return assignedText;

            return await CanHaveExpertiseAsync(userId)
                ? storedExpertise
                : null;
        }
        private static string JoinExpertiseNames(string primary, System.Collections.Generic.List<string> all)
            => all != null && all.Count > 0 ? string.Join("، ", all) : primary;
    }
}
