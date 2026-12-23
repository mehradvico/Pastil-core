using Application.Common.Enumerable;
using Entities.Entities.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using System.Linq;

namespace Application.Common.Security
{
    public static class SuperAdminIdentity
    {
        /// <summary>کلید HttpContext.Items؛ فقط OnTokenValidatedService بعد از تطبیق با دیتابیس آن را می‌گذارد (از کلاینت قابل جعل نیست).</summary>
        public const string VerifiedItemKey = "Pastil.SuperAdminVerified";

        public const string MobileConfigKey = "SuperAdmin:Mobile";
        public const string AdditionalMobilesConfigKey = "SuperAdmin:AdditionalMobiles";
        public const string PrimaryRoleLabel = nameof(RoleEnum.PrimaryAdmin);
        public static readonly long[] AdminRoleIds = { (long)RoleEnum.Admin, (long)RoleEnum.PrimaryAdmin };
        public const string AdminAreaPermissionItemKey = "Pastil.AdminAreaPermissionVerified";
        public const string CustomerMfaDeviceName = "customer-mfa";

        public static bool HasCustomerMfa(UserToken token) => token.DeviceName == CustomerMfaDeviceName;

        public static bool IsPrimaryRole(long roleId) => roleId == (long)RoleEnum.PrimaryAdmin;
        public static bool IsBuiltInAdminRole(long? roleId) =>
            roleId.HasValue && AdminRoleIds.Contains(roleId.Value);

        public static bool HasAdminPanelAccess(User user) =>
            user != null && (IsBuiltInAdminRole(user.RoleId) ||
                user.Role?.Permissions?.Any(p => !p.Deleted &&
                    string.Equals(p.Area, "Admin", System.StringComparison.OrdinalIgnoreCase) &&
                    p.Controller != null && p.Action != null) == true);

        public static bool HasTarantulaAccess(User user) =>
            user?.Role?.Permissions?.Any(p => !p.Deleted &&
                TarantulaDirectLogin.Matches(p.Area, p.Controller, p.Action)) == true;

        /// <summary>۰۹۱۲… / +98912… / ۹۸۹۱۲… و ارقام فارسی → ۰۹۱۲…</summary>
        public static string NormalizeMobile(string mobile)
        {
            if (string.IsNullOrWhiteSpace(mobile))
                return string.Empty;

            var digits = new string(mobile.Select(ToEnglishDigit).Where(char.IsDigit).ToArray());
            if (digits.StartsWith("0098")) digits = digits.Substring(4);
            else if (digits.StartsWith("98") && digits.Length == 12) digits = digits.Substring(2);
            if (digits.Length == 10 && digits.StartsWith("9")) digits = "0" + digits;
            return digits;
        }

        private static char ToEnglishDigit(char c) =>
            c >= '۰' && c <= '۹' ? (char)('0' + (c - '۰')) :
            c >= '٠' && c <= '٩' ? (char)('0' + (c - '٠')) : c;

        public static string ConfiguredMobile(IConfiguration configuration) =>
            NormalizeMobile(configuration?[MobileConfigKey]);

        public static string[] ConfiguredMobiles(IConfiguration configuration) =>
            new[] { ConfiguredMobile(configuration) }
                .Concat(configuration?[AdditionalMobilesConfigKey]?.Split(',') ?? System.Array.Empty<string>())
                .Select(NormalizeMobile)
                .Where(mobile => mobile.Length == 11 && mobile.StartsWith("09") && mobile.All(char.IsDigit))
                .Distinct()
                .ToArray();

        public static bool Matches(User user) =>
            user != null && !user.Deleted && !user.Locked && IsPrimaryRole(user.RoleId);

        /// <summary>آیا درخواست جاری از طرف ادمین اصلیِ تأییدشده (توسط OnTokenValidatedService) است؟</summary>
        public static bool IsVerified(HttpContext context) =>
            context?.Items != null &&
            context.Items.TryGetValue(VerifiedItemKey, out var verified) &&
            verified is true;

        public static bool IsVerified(IHttpContextAccessor accessor) => IsVerified(accessor?.HttpContext);
    }
}
