using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Security;
using Application.Common.Helpers;
using Application.Services.Accounting.UserTokenSrv.Dto;
using Application.Services.Accounting.UserTokenSrv.Iface;
using AutoMapper;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Application.Common.Interface;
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
            long? rotatedFromTokenId, string deviceName, Guid sessionId, string installationKeyHash,
            bool adminMfaVerified = false)
        {
            if (user == null || user.Deleted || user.Locked)
                throw new InvalidOperationException("Cannot issue a token for an unavailable account.");
            var userToken = CreateUserTokenDto(user, isAdmin);
            var now = DateTime.UtcNow;
            var refreshExpiration = refreshTokenExpiresAt ??
                now.AddMinutes(GetRefreshExpirationMinutes(user, isAdmin, rememberMe));
            var tokenExpiration = now.AddMinutes(Convert.ToInt32(userToken.TokenExpires));
            var roleId = deviceName == SuperAdminIdentity.CustomerMfaDeviceName
                ? (long)RoleEnum.Customer
                : userToken.RoleId;

            if (tokenExpiration > refreshExpiration)
                tokenExpiration = refreshExpiration;

            tokenExpiration = DateTimeOffset.FromUnixTimeSeconds(new DateTimeOffset(tokenExpiration).ToUnixTimeSeconds()).UtcDateTime;
            var claims = new List<Claim>
                {
                    new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("D")),
                    new Claim ("UserId", userToken.UserId.ToString()),
                    new Claim ("FirstName",  userToken.FirstName??" "),
                    new Claim ("LastName",  userToken.LastName??" "),
                    new Claim ("RoleId",  roleId.ToString()),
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
            item.AdminMfaVerified = adminMfaVerified && PanelSessionDevice.IsPanelSession(deviceName);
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

        private static string HashRefresh(string value) =>
            value.StartsWith("p1.", StringComparison.Ordinal) ? "p1:" + value.Tosha256Hash() : value.Tosha256Hash();

        private Task<UserToken> LocateAsync(string refreshToken)
        {
            var refresh = HashRefresh(refreshToken);
            return _context.UserTokens.AsNoTracking().FirstOrDefaultAsync(x => x.RefreshTokenHash == refresh);
        }

        public async Task<BaseResultDto> RefreshTokenAsync(RefreshTokenDto input, string installationKeyHash = null, Guid? operation = null)
        {
            long? userId = null;
            try
            {
                var match = await LocateAsync(input.RefreshToken);
                userId = match?.UserId;
                var result = await RotateAsync(input, match, installationKeyHash, operation);
                if (result is SessionError error)
                    _audit.Failure("RefreshToken", userId, detail: error.ErrorCode);
                return result;
            }
            catch (Exception)
            {
                _audit.Failure("RefreshToken", userId, detail: SessionError.Temporary);
                throw;
            }
        }

        private async Task<BaseResultDto> RotateAsync(RefreshTokenDto input, UserToken match,
            string installationKeyHash, Guid? operation)
        {
            var inputHash = operation.HasValue ? InstallationProofService.InputHash(input) : null;
            await using var tx = await _context.BeginTransactionAsync(IsolationLevel.RepeatableRead);
            if (operation.HasValue && installationKeyHash != null)
            {
                await _context.AcquireTransactionLockAsync($"refresh-op:{installationKeyHash}:{operation:D}");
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

            var source = await _context.UserTokens.IgnoreQueryFilters().AsTracking().Include(x => x.User).ThenInclude(u => u.Role).ThenInclude(r => r.Permissions)
                .SingleOrDefaultAsync(x => x.Id == match.Id);
            if (source == null) return new SessionError(SessionError.Token);
            if (source.InstallationKeyHash != installationKeyHash || (source.InstallationKeyHash != null) != operation.HasValue)
            {
                if (source.InstallationKeyHash != null && installationKeyHash != null)
                    _audit.Failure("RefreshTokenTheft", source.UserId, detail: "installation_key_mismatch");
                return new SessionError(SessionError.Proof);
            }
            if (!string.IsNullOrWhiteSpace(input.Token) && source.TokenHash != input.Token.Tosha256Hash())
                return new SessionError(SessionError.Token);
            if (source.User == null || source.User.Deleted || source.User.Locked)
                return new SessionError(SessionError.Account);
            var customerMfaVerified = SuperAdminIdentity.HasCustomerMfa(source);
            if (SuperAdminIdentity.HasAdminPanelAccess(source.User) &&
                !PanelSessionDevice.HasVerifiedMfa(source) && !customerMfaVerified)
                return new SessionError(SessionError.Expired);
            if (!PanelSessionDevice.Matches(source.DeviceName, input.DeviceId))
            {
                if (!string.IsNullOrWhiteSpace(input.DeviceId))
                    _audit.Failure("RefreshTokenTheft", source.UserId, detail: "panel_device_mismatch");
                return new SessionError(SessionError.Proof);
            }
            if (source.Deleted)
                return operation.HasValue ? await RecoverAsync(source, operation.Value) : await RecoverLegacyAsync(source);

            if (source.RefreshTokenExp <= DateTime.UtcNow)
                return new SessionError(SessionError.Expired);

            var panel = PanelSessionDevice.IsPanelSession(source.DeviceName) ||
                (!customerMfaVerified && installationKeyHash == null && input.IsAdmin);
            source.Deleted = true;
            source.SessionId ??= Guid.NewGuid();
            var next = Issue(source.User, panel, !panel || WasRemembered(source, source.User), null,
                source.Id, source.DeviceName, source.SessionId.Value, installationKeyHash, source.AdminMfaVerified);
            source.RefreshOperationId = operation;
            source.RefreshInputHash = inputHash;
            source.RecoverUntilUtc = DateTime.UtcNow + (operation.HasValue
                ? TimeSpan.FromHours(RefreshRecoveryProtection.WindowHours)
                : TokenRotationPolicy.RefreshGracePeriod);
            source.EncryptedReplacement = recovery.Seal(source, next);
            if (operation.HasValue && source.RotatedFromTokenId.HasValue)
            {
                await _context.UserTokens.Where(x => x.Id == source.RotatedFromTokenId)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.EncryptedReplacement, (string)null)
                        .SetProperty(x => x.RecoverUntilUtc, (DateTime?)null));
            }
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return new BaseResultDto<UserTokenDto>(true, next);
        }

        private async Task<BaseResultDto> RecoverLegacyAsync(UserToken source)
        {
            if (source.SessionId == null) return new SessionError(SessionError.Revoked);
            var current = await _context.UserTokens.Where(x => x.UserId == source.UserId &&
                    x.SessionId == source.SessionId && !x.Deleted)
                .OrderByDescending(x => x.Id).Select(x => new { x.RotatedFromTokenId, x.RefreshTokenExp })
                .FirstOrDefaultAsync();
            if (current == null) return new SessionError(SessionError.Revoked);

            var now = DateTime.UtcNow;
            if (current.RefreshTokenExp <= now) return new SessionError(SessionError.Expired);
            if (!source.RecoverUntilUtc.HasValue || source.RecoverUntilUtc.Value <= now)
                return new SessionError(SessionError.Revoked);
            if (current.RotatedFromTokenId != source.Id) return new SessionError(SessionError.Superseded);

            return new BaseResultDto<UserTokenDto>(true, recovery.Open(source));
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
            return new BaseResultDto<UserTokenDto>(true, recovery.Open(source));
        }
        private CreateUserTokenDto CreateUserTokenDto(User user, bool isAdmin = false)
        {
            var adminPanelSession = isAdmin && SuperAdminIdentity.IsBuiltInAdminRole(user.RoleId);
            var createToken = new CreateUserTokenDto()
            {
                UserId = user.Id,
                RoleId = user.RoleId,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Issuer = configuration["JWtConfig:issuer"],
                Audience = configuration["JWtConfig:audience"],
                JwtKey = configuration["JWtConfig:key"],
                TokenExpires = adminPanelSession ? configuration["JWtConfig:expires_admin_minutes"] : configuration["JWtConfig:expires_user_minutes"],
                RefreshExpires = adminPanelSession ? configuration["JWtConfig:refresh_expires_admin_minutes"] : configuration["JWtConfig:refresh_expires_user_minutes"],
                Provider = "windows",
                DeviceName = "vico"
            };
            return createToken;
        }

        private int GetNonPersistentRefreshMinutes(User user)
        {
            var configuredValue = SuperAdminIdentity.IsBuiltInAdminRole(user.RoleId)
                ? configuration["JWtConfig:refresh_expires_admin_minutes"]
                : configuration["JWtConfig:refresh_expires_user_minutes"];
            return Convert.ToInt32(configuredValue);
        }

        private bool WasRemembered(UserToken token, User user)
        {
            // Older admin sessions could have used the user duration before role IDs were used.
            var nonPersistent = Math.Max(GetNonPersistentRefreshMinutes(user),
                Convert.ToInt32(configuration["JWtConfig:refresh_expires_user_minutes"]));
            return (token.RefreshTokenExp - token.CreateDate).TotalMinutes > nonPersistent + 1;
        }

        private int GetRefreshExpirationMinutes(
            User user,
            bool isAdmin,
            bool rememberMe)
        {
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

            return GetNonPersistentRefreshMinutes(user);
        }
        public async Task<int> PurgeExpiredAsync()
        {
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
            var row = await LocateAsync(pair.RefreshToken);
            if (row == null || row.TokenHash != pair.Token.Tosha256Hash()) return new SessionError(SessionError.Token);
            return await CloseSessionAsync(row, installationKeyHash);
        }

        public async Task<BaseResultDto> SignOutWithRefreshAsync(RefreshTokenDto input)
        {
            var row = await LocateAsync(input.RefreshToken);
            if (row == null || (!string.IsNullOrWhiteSpace(input.Token) && row.TokenHash != input.Token.Tosha256Hash()))
                return new SessionError(SessionError.Token);
            if (!PanelSessionDevice.Matches(row.DeviceName, input.DeviceId))
                return new SessionError(SessionError.Proof);
            return await CloseSessionAsync(row, null, requireLiveRefresh: true);
        }

        private async Task<BaseResultDto> CloseSessionAsync(UserToken row, string installationKeyHash, bool requireLiveRefresh = false)
        {
            if (row == null) return new SessionError(SessionError.Token);
            if (installationKeyHash != row.InstallationKeyHash)
                return new SessionError(SessionError.Proof);
            await using var tx = await _context.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await _context.AcquireTransactionLockAsync($"user-session:{row.UserId}");
            var source = await _context.UserTokens.Where(x => x.Id == row.Id)
                .Select(x => new { x.SessionId, x.Deleted, x.RefreshTokenExp, x.RecoverUntilUtc }).SingleOrDefaultAsync();
            if (source == null) return new SessionError(SessionError.Token);
            var session = source.SessionId;
            var family = _context.UserTokens.Where(x => x.UserId == row.UserId && (x.Id == row.Id || (session != null && x.SessionId == session)));
            if (requireLiveRefresh)
            {
                var now = DateTime.UtcNow;
                if (!source.Deleted && source.RefreshTokenExp <= now)
                    return new SessionError(SessionError.Expired);
                if (source.Deleted && (!source.RecoverUntilUtc.HasValue || source.RecoverUntilUtc.Value <= now ||
                    !await family.AnyAsync(x => x.RotatedFromTokenId == row.Id && !x.Deleted && x.RefreshTokenExp > now)))
                    return new SessionError(SessionError.Revoked);
            }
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
            bool preserveExistingSessions = false,
            string installationKeyHash = null,
            bool adminMfaVerified = false,
            bool customerMfaVerified = false)
        {
            await using var transaction = await _context.BeginTransactionAsync(
                IsolationLevel.Serializable);
            await _context.AcquireTransactionLockAsync($"user-session:{user.Id}");
            var account = await _context.Users.AsNoTracking().Include(x => x.Role).ThenInclude(role => role.Permissions)
                .SingleOrDefaultAsync(x => x.Id == user.Id && !x.Locked && !x.Deleted);
            if (account == null)
                return new SessionError(SessionError.Account);
            if ((adminMfaVerified || customerMfaVerified) &&
                (!string.Equals(account.Mobile, user.Mobile, StringComparison.Ordinal) ||
                 !string.Equals(account.Password, user.Password, StringComparison.Ordinal)))
                return new SessionError(SessionError.Account);

            if (!preserveExistingSessions)
            {
                await _context.UserTokens.Where(x => x.UserId == user.Id && (!x.Deleted || x.EncryptedReplacement != null))
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Deleted, true)
                        .SetProperty(x => x.EncryptedReplacement, (string)null));
            }

            if (SuperAdminIdentity.HasAdminPanelAccess(account) && !adminMfaVerified && !customerMfaVerified)
            {
                await transaction.CommitAsync();
                return new BaseResultDto(true, Resource.Notification.SessionEndedSignInAgain);
            }

            var sessionDeviceName = customerMfaVerified ? SuperAdminIdentity.CustomerMfaDeviceName :
                isAdmin ? PanelSessionDevice.BuildName(deviceId) : null;
            var newToken = Issue(account, isAdmin, rememberMe, null, null, sessionDeviceName,
                Guid.NewGuid(), installationKeyHash, adminMfaVerified);
            await transaction.CommitAsync();
            return new BaseResultDto<UserTokenDto>(isSuccess: true, newToken);
        }
    }
}
