using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Helpers;
using Application.Services.Accounting.UserTokenSrv.Dto;
using Application.Services.Accounting.UserTokenSrv.Iface;
using AutoMapper;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.Accounting.UserTokenSrv.Srv
{
    public class UserTokenService : IUserTokenService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IConfiguration configuration;
        private readonly Application.Common.Security.ISecurityAudit _audit;

        private readonly RefreshRecoveryProtection recovery;

        public UserTokenService(IDataBaseContext _context, IConfiguration configuration, IMapper mapper, Application.Common.Security.ISecurityAudit audit, RefreshRecoveryProtection recovery)
        {
            this.recovery = recovery;
            this._audit = audit;
            this._context = _context;
            this.configuration = configuration;
            this.mapper = mapper;
        }
        public UserTokenDto CreateToken(
            User user,
            bool isAdmin = false,
            bool rememberMe = false,
            DateTime? refreshTokenExpiresAt = null,
            long? rotatedFromTokenId = null,
            string deviceName = null) =>
            Issue(user, isAdmin, rememberMe, refreshTokenExpiresAt, rotatedFromTokenId, deviceName, Guid.NewGuid(), null);

        private UserTokenDto Issue(User user, bool isAdmin, bool rememberMe, DateTime? refreshTokenExpiresAt,
            long? rotatedFromTokenId, string deviceName, Guid sessionId, string installationKeyHash)
        {
            if (user == null || user.Deleted || user.Locked)
                throw new InvalidOperationException("Cannot issue a token for an unavailable account.");
            var userToken = CreateUserTokenDto(user, isAdmin);
            var now = DateTime.UtcNow;
            var refreshExpiration = refreshTokenExpiresAt ??
                now.AddMinutes(GetRefreshExpirationMinutes(user, isAdmin, rememberMe));
            var tokenExpiration = now.AddMinutes(Convert.ToInt32(userToken.TokenExpires));

            if (tokenExpiration > refreshExpiration)
                tokenExpiration = refreshExpiration;

            tokenExpiration = DateTimeOffset.FromUnixTimeSeconds(new DateTimeOffset(tokenExpiration).ToUnixTimeSeconds()).UtcDateTime;
            var claims = new List<Claim>
                {
                    new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("D")),
                    new Claim ("UserId", userToken.UserId.ToString()),
                    new Claim ("FirstName",  userToken.FirstName??" "),
                    new Claim ("LastName",  userToken.LastName??" "),
                    new Claim ("RoleId",  userToken.RoleId.ToString()),
                };
            string key = userToken.JwtKey;
            var secretKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
            var credentials = new SigningCredentials(secretKey, SecurityAlgorithms.HmacSha256);
            var token = new JwtSecurityToken(
                issuer: userToken.Issuer,
                audience: userToken.Audience,
                expires: tokenExpiration,
                notBefore: now,
                claims: claims,
                signingCredentials: credentials
                );
            var jwtToken = new JwtSecurityTokenHandler().WriteToken(token);

            var refreshToken = installationKeyHash == null ? Guid.NewGuid().ToString() :
                "p1." + Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            var item = mapper.Map<UserToken>(userToken);
            item.TokenExp = tokenExpiration;
            item.RefreshTokenExp = refreshExpiration;
            item.CreateDate = now;
            item.Deleted = false;
            item.RefreshTokenHash = HashRefresh(refreshToken);
            item.SessionId = sessionId;
            item.InstallationKeyHash = installationKeyHash;
            item.TokenHash = jwtToken.Tosha256Hash();
            item.RotatedFromTokenId = rotatedFromTokenId;
            if (deviceName != null)
                item.DeviceName = deviceName;
            _context.UserTokens.Add(item);
            _context.SaveChanges();
            var result = new UserTokenDto()
            {
                UserId = userToken.UserId,
                RefreshToken = refreshToken,
                RefreshProtocol = installationKeyHash == null ? null : "dpop-v1",
                Token = jwtToken,
                FirstName = userToken.FirstName,
                LastName = userToken.LastName,
                TokenExp = item.TokenExp,
                RefreshTokenExp = item.RefreshTokenExp
            };
            return result;

        }

        // Old binaries only look up SHA256(rawToken). A bound refresh cannot enter their bearer-only path.
        private static string HashRefresh(string value) =>
            value.StartsWith("p1.", StringComparison.Ordinal) ? "p1:" + value.Tosha256Hash() : value.Tosha256Hash();

        private async Task<UserToken> LocateAsync(RefreshTokenDto input)
        {
            var access = input.Token.Tosha256Hash();
            var refresh = HashRefresh(input.RefreshToken);
            return await _context.UserTokens.AsNoTracking()
                .FirstOrDefaultAsync(x => x.RefreshTokenHash == refresh && x.TokenHash == access);
        }

        public async Task<BaseResultDto> RefreshTokenAsync(RefreshTokenDto input, string installationKeyHash = null, Guid? operation = null)
        {
            var match = await LocateAsync(input);
            var inputHash = InstallationProofService.InputHash(input);
            await using var tx = await _context.BeginTransactionAsync(IsolationLevel.RepeatableRead);
            if (operation.HasValue && installationKeyHash != null)
            {
                await _context.AcquireTransactionLockAsync($"refresh-op:{installationKeyHash}:{operation:D}");
                // Lock the account before touching receipt rows. Rotations, replay and logout use this order.
            }
            if (match != null)
            {
                if (match.InstallationKeyHash == null)
                    await _context.AcquireTransactionLockAsync($"token-refresh:{match.RefreshTokenHash}");
                await _context.AcquireTransactionLockAsync($"user-session:{match.UserId}");
            }
            if (operation.HasValue && installationKeyHash != null)
            {
                var used = await _context.UserTokens.Where(x => x.InstallationKeyHash == installationKeyHash &&
                    x.RefreshOperationId == operation).Select(x => new { x.Id, x.RefreshInputHash }).SingleOrDefaultAsync();
                if (used != null && (used.Id != match?.Id || used.RefreshInputHash != inputHash))
                    return new SessionError(SessionError.Conflict);
            }
            if (match == null) return new SessionError(SessionError.Token);

            var source = await _context.UserTokens.AsTracking().Include(x => x.User).ThenInclude(u => u.Role)
                .SingleOrDefaultAsync(x => x.Id == match.Id);
            if (source == null) return new SessionError(SessionError.Token);
            if (source.InstallationKeyHash != installationKeyHash || (source.InstallationKeyHash != null) != operation.HasValue)
            {
                _audit.Failure("InstallationProof", detail: "session_key_mismatch");
                return new SessionError(SessionError.Proof);
            }
            if (source.User == null || source.User.Deleted || source.User.Locked)
                return new SessionError(SessionError.Account);

            if (source.Deleted && source.InstallationKeyHash != null)
                return await RecoverAsync(source, operation.Value);

            if (source.RefreshTokenExp <= DateTime.UtcNow)
                return new SessionError(SessionError.Expired);
            if (source.Deleted)
            {
                var cutoff = DateTime.UtcNow - TokenRotationPolicy.GracePeriod;
                var children = _context.UserTokens.Where(x => x.RotatedFromTokenId == source.Id);
                if (!await children.AnyAsync(x => !x.Deleted && x.RefreshTokenExp > DateTime.UtcNow))
                {
                    // A signed-out chain must never be resurrected by the legacy grace path.
                    if (source.SessionId == null || !await _context.UserTokens.AnyAsync(x =>
                        x.SessionId == source.SessionId && !x.Deleted && x.RefreshTokenExp > DateTime.UtcNow))
                        return new SessionError(SessionError.Revoked);
                }
                var outcome = RefreshReuseRules.Classify(await children.AnyAsync(),
                    await children.AnyAsync(x => !x.Deleted && x.CreateDate >= cutoff && x.RefreshTokenExp > DateTime.UtcNow),
                    PanelSessionDevice.Matches(source.DeviceName, input.DeviceId), PanelSessionDevice.IsPanelSession(source.DeviceName));
                if (outcome == RefreshReuseOutcome.SessionEnded) return new SessionError(SessionError.Revoked);
                if (outcome == RefreshReuseOutcome.TheftRevokeAll)
                {
                    await _context.UserTokens.Where(x => x.UserId == source.UserId && !x.Deleted)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Deleted, true));
                    await tx.CommitAsync();
                    _audit.Failure("RefreshTokenTheft", source.UserId, detail: "legacy_reuse");
                    return new SessionError(SessionError.Revoked, Resource.Notification.SessionRevokedTokenReuseDetected);
                }
            }
            else if (!PanelSessionDevice.Matches(source.DeviceName, input.DeviceId))
            {
                if (installationKeyHash != null) return new SessionError(SessionError.Proof);
                await RevokePanelSessionsAsync(source.UserId);
                await tx.CommitAsync();
                _audit.Failure("RefreshTokenTheft", source.UserId, detail: "legacy_panel_device_mismatch");
                return new SessionError(SessionError.Revoked);
            }

            var panel = PanelSessionDevice.IsPanelSession(source.DeviceName) || (installationKeyHash == null && input.IsAdmin);
            source.Deleted = true;
            source.SessionId ??= Guid.NewGuid();
            var next = Issue(source.User, panel, !panel || WasRemembered(source, source.User), null,
                source.Id, source.DeviceName, source.SessionId.Value, installationKeyHash);
            if (operation.HasValue)
            {
                source.RefreshOperationId = operation;
                source.RefreshInputHash = inputHash;
                source.RecoverUntilUtc = DateTime.UtcNow.AddHours(RefreshRecoveryProtection.WindowHours);
                source.EncryptedReplacement = recovery.Seal(source, next);
                if (source.RotatedFromTokenId.HasValue)
                {
                    // The predecessor can never be recovered again. Keep only its operation identity.
                    await _context.UserTokens.Where(x => x.Id == source.RotatedFromTokenId)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.EncryptedReplacement, (string)null)
                            .SetProperty(x => x.RecoverUntilUtc, (DateTime?)null));
                }
                await _context.SaveChangesAsync();
            }
            await tx.CommitAsync();
            return new BaseResultDto<UserTokenDto>(true, next);
        }

        private async Task<BaseResultDto> RecoverAsync(UserToken source, Guid operation)
        {
            if (source.RefreshOperationId == null) return new SessionError(SessionError.Revoked);
            var successor = await _context.UserTokens.Where(x => x.RotatedFromTokenId == source.Id &&
                x.SessionId == source.SessionId && x.InstallationKeyHash == source.InstallationKeyHash)
                .Select(x => new { x.Deleted, x.RefreshOperationId, x.RefreshTokenExp }).SingleOrDefaultAsync();
            if (successor == null || (successor.Deleted && successor.RefreshOperationId == null))
                return new SessionError(SessionError.Revoked);
            if (successor.Deleted)
            {
                var liveExpiry = await _context.UserTokens.Where(x => x.SessionId == source.SessionId && !x.Deleted)
                    .MaxAsync(x => (DateTime?)x.RefreshTokenExp);
                if (liveExpiry == null) return new SessionError(SessionError.Revoked);
                if (liveExpiry <= DateTime.UtcNow) return new SessionError(SessionError.Expired);
            }
            if (successor.Deleted || source.RefreshOperationId != operation) return new SessionError(SessionError.Superseded);
            if (successor.RefreshTokenExp <= DateTime.UtcNow) return new SessionError(SessionError.Expired);
            if (source.RecoverUntilUtc <= DateTime.UtcNow || source.RecoverUntilUtc == null)
                return new SessionError(SessionError.Window);
            // An absent/corrupt envelope before expiry is an infrastructure error. Never mint on recovery.
            return new BaseResultDto<UserTokenDto>(true, recovery.Open(source));
        }
        private CreateUserTokenDto CreateUserTokenDto(User user, bool isAdmin = false)
        {
            var createToken = new CreateUserTokenDto()
            {
                UserId = user.Id,
                RoleId = user.RoleId,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Issuer = configuration["JWtConfig:issuer"],
                Audience = configuration["JWtConfig:audience"],
                JwtKey = configuration["JWtConfig:key"],
                TokenExpires = user.Role.Label == RoleEnum.Admin.ToString() && isAdmin ? configuration["JWtConfig:expires_admin_minutes"] : configuration["JWtConfig:expires_user_minutes"],
                RefreshExpires = user.Role.Label == RoleEnum.Admin.ToString() && isAdmin ? configuration["JWtConfig:refresh_expires_admin_minutes"] : configuration["JWtConfig:refresh_expires_user_minutes"],
                Provider = "windows",
                DeviceName = "vico"
            };
            return createToken;
        }

        // پنجره‌ی refresh نشست «بدون مرا به خاطر بسپار» (idle timeout)؛ نشست ماندگار پنجره‌ای بلندتر دارد.
        private int GetNonPersistentRefreshMinutes(User user)
        {
            var configuredValue = user.Role.Label == RoleEnum.Admin.ToString()
                ? configuration["JWtConfig:refresh_expires_admin_minutes"]
                : configuration["JWtConfig:refresh_expires_user_minutes"];
            return Convert.ToInt32(configuredValue);
        }

        // نشستِ پنل ماندگار (remember-me) بوده اگر طول پنجره‌ی refreshش از پنجره‌ی غیرماندگار بیشتر باشد
        // (ستون جدیدی برای «به خاطر بسپار» نداریم؛ از همین اختلاف طول استنباط می‌شود).
        private bool WasRemembered(UserToken token, User user)
        {
            var nonPersistent = GetNonPersistentRefreshMinutes(user);
            return (token.RefreshTokenExp - token.CreateDate).TotalMinutes > nonPersistent + 1;
        }

        // کارمند پذیرفته‌شده‌ی ارائه‌دهنده (ProviderUser) یا پرسنل پذیرفته‌شده‌ی کلینیک/مربی/آرایشگاه/مرکز.
        private async Task<bool> IsPartnerAsync(long userId)
        {
            if (await _context.Providers.AnyAsync(p => p.UserId == userId && !p.Deleted && p.Active && p.Approved))
                return true;

            if (await _context.Clinics.AnyAsync(c => c.OwnerId == userId && !c.Deleted)
                || await _context.Coaches.AnyAsync(c => c.OwnerId == userId && !c.Deleted)
                || await _context.Groomers.AnyAsync(c => c.OwnerId == userId && !c.Deleted)
                || await _context.Stores.AnyAsync(s => !s.Deleted && (s.Users.Any(u => u.Id == userId) || (s.ProviderId != null && !s.Provider.Deleted && s.Provider.UserId == userId)))
                || await _context.Pansions.AnyAsync(p => !p.Deleted && p.ProviderId != null && !p.Provider.Deleted && p.Provider.UserId == userId)
                || await _context.Schools.AnyAsync(s => !s.Deleted && s.ProviderId != null && !s.Provider.Deleted && s.Provider.UserId == userId))
                return true;

            if (await _context.ProviderUsers.AnyAsync(u => u.UserId == userId && !u.Deleted && u.Active && u.UserAccept == true
                    && !u.Provider.Deleted && u.Provider.Active))
                return true;
            if (await _context.ClinicUsers.AnyAsync(u => u.UserId == userId && !u.Deleted && u.Active && u.UserAccept == true))
                return true;
            if (await _context.CoachUsers.AnyAsync(u => u.UserId == userId && !u.Deleted && u.Active && u.UserAccept == true))
                return true;
            if (await _context.GroomerUsers.AnyAsync(u => u.UserId == userId && !u.Deleted && u.Active && u.UserAccept == true))
                return true;

            return false;
        }

        private async Task RevokePanelSessionsAsync(long userId)
        {
            await _context.UserTokens
                .Where(x => x.UserId == userId && !x.Deleted && x.DeviceName != null && x.DeviceName.StartsWith(PanelSessionDevice.Prefix))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.Deleted, true));
        }

        private int GetRefreshExpirationMinutes(
            User user,
            bool isAdmin,
            bool rememberMe)
        {
            // پنل + «مرا به خاطر بسپار»: پنجره‌ی لغزنده‌ی ماندگار ولی معقول (پیش‌فرض ۷ روز = همان وعده‌ی UI صفحه‌ی ورود پنل، قبلاً یک سال).
            if (isAdmin && rememberMe)
            {
                return int.TryParse(
                    configuration["JWtConfig:admin_persistent_session_minutes"],
                    out var adminPersistentMinutes) && adminPersistentMinutes > 0
                    ? adminPersistentMinutes
                    : 7 * 24 * 60;
            }

            if (!isAdmin)
            {
                return int.TryParse(
                    configuration["JWtConfig:persistent_session_minutes"],
                    out var persistentMinutes)
                    ? persistentMinutes
                    : 7 * 24 * 60;
            }

            var configuredValue = user.Role.Label == RoleEnum.Admin.ToString()
                ? configuration["JWtConfig:refresh_expires_admin_minutes"]
                : configuration["JWtConfig:refresh_expires_user_minutes"];

            return Convert.ToInt32(configuredValue);
        }
        public async Task<int> PurgeExpiredAsync()
        {
            // ۳۰ روز نگهداری بعد از انقضا: بسیار بیشتر از پنجره‌ی تشخیص «استفاده‌ی مجدد از refresh token» (چند ثانیه) است
            var cutoff = DateTime.UtcNow.AddDays(-30);
            return await _context.UserTokens
                .Where(token => token.RefreshTokenExp < cutoff)
                .ExecuteDeleteAsync();
        }

        public async Task PurgeRecoveryDataAsync()
        {
            var now = DateTime.UtcNow;
            await _context.UserTokens.Where(x => x.RecoverUntilUtc <= now)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.EncryptedReplacement, (string)null)
                    .SetProperty(x => x.RecoverUntilUtc, (DateTime?)null));
            await _context.UsedInstallationProofs.Where(x => x.ExpiresUtc <= now).ExecuteDeleteAsync();
        }

        public async Task<BaseResultDto> SignOut(string token)
        {
            if (string.IsNullOrEmpty(token)) return new SessionError(SessionError.Token);
            var hashed = token.Tosha256Hash();
            var row = await _context.UserTokens.FirstOrDefaultAsync(x => x.TokenHash == hashed);
            return await CloseSessionAsync(row, null);
        }

        public async Task<BaseResultDto> SignOutBoundAsync(RefreshTokenDto pair, string installationKeyHash)
        {
            if (installationKeyHash == null) return new SessionError(SessionError.Proof);
            return await CloseSessionAsync(await LocateAsync(pair), installationKeyHash);
        }

        private async Task<BaseResultDto> CloseSessionAsync(UserToken row, string installationKeyHash)
        {
            if (row == null) return new SessionError(SessionError.Token);
            if (installationKeyHash != row.InstallationKeyHash)
                return new SessionError(SessionError.Proof);
            await using var tx = await _context.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await _context.AcquireTransactionLockAsync($"user-session:{row.UserId}");
            // Reread after the lock: a concurrent first rotation may just have assigned a legacy family.
            var session = await _context.UserTokens.Where(x => x.Id == row.Id).Select(x => x.SessionId).FirstOrDefaultAsync();
            var family = _context.UserTokens.Where(x => x.UserId == row.UserId && (x.Id == row.Id || (session != null && x.SessionId == session)));
            await family.Where(x => !x.Deleted || x.EncryptedReplacement != null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Deleted, true).SetProperty(x => x.EncryptedReplacement, (string)null));
            await tx.CommitAsync();
            return new BaseResultDto(true);
        }


        public async Task<BaseResultDto> ResetTokenAsync(
            User user,
            bool isAdmin = false,
            bool rememberMe = false,
            string deviceId = null,
            bool revokeOnlySameClientKind = false,
            string installationKeyHash = null)
        {
            await using var transaction = await _context.BeginTransactionAsync(
                IsolationLevel.Serializable);
            await _context.AcquireTransactionLockAsync($"user-session:{user.Id}");
            if (!await _context.Users.AnyAsync(x => x.Id == user.Id && !x.Locked && !x.Deleted))
                return new SessionError(SessionError.Account);

            // ادمین در پنل و کلاینت عادی مجموعاً سه نشست دارد. سایر کاربران همچنان فقط نشست‌های هم‌نوع را می‌بندند.
            // مسیرهای حساس (ریست رمز، تغییر موبایل...) همچنان revokeOnlySameClientKind=false و همه را می‌بندند.
            var revocable = _context.UserTokens.Where(x => x.UserId == user.Id && !x.Deleted);
            if (revokeOnlySameClientKind)
            {
                // نقش‌های تفویض‌شده‌ی دارای دسترسی Admin نیز حساب ادمین محسوب می‌شوند.
                var isAdminAccount = user.RoleId == (long)RoleEnum.Admin ||
                    (user.Role?.Permissions?.Any(p => !p.Deleted && p.Area == "Admin") == true);
                if (!isAdminAccount)
                    revocable = isAdmin
                        ? revocable.Where(x => x.DeviceName != null && x.DeviceName.StartsWith(PanelSessionDevice.Prefix))
                        : revocable.Where(x => x.DeviceName == null || !x.DeviceName.StartsWith(PanelSessionDevice.Prefix));

                // تازه‌ترین نشست‌های زنده می‌مانند؛ برای ادمین شمارش پنل و کلاینت مشترک است.
                var keep = SessionLimitRules.SessionsToKeepOnSignIn(
                    configuration[SessionLimitRules.ConfigKey],
                    isAdmin,
                    !isAdminAccount && !isAdmin && await IsPartnerAsync(user.Id),
                    isAdminAccount);
                if (keep > 0)
                {
                    var now = DateTime.UtcNow;
                    var keptIds = await revocable
                        .Where(x => x.RefreshTokenExp > now)
                        .OrderByDescending(x => x.CreateDate)
                        .ThenByDescending(x => x.Id)
                        .Select(x => x.Id)
                        .Take(keep)
                        .ToListAsync();
                    if (keptIds.Count > 0)
                    {
                        revocable = revocable.Where(x => !keptIds.Contains(x.Id));
                        _audit.Success(isAdminAccount ? "SignIn.AdminMultiSession" : "SignIn.ProviderOwnerMultiSession",
                            user.Id, detail: "kept=" + keptIds.Count);
                    }
                }
            }
            await revocable.ExecuteUpdateAsync(setters => setters
                .SetProperty(token => token.Deleted, true));

            var newToken = Issue(user, isAdmin, rememberMe, null, null,
                isAdmin ? PanelSessionDevice.BuildName(deviceId) : null, Guid.NewGuid(), installationKeyHash);
            await transaction.CommitAsync();
            return new BaseResultDto<UserTokenDto>(isSuccess: true, newToken);
        }
    }
}
