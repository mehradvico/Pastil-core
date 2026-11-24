using Application.Common.Enumerable;
using Application.Services.Dto;
using System.Collections.Generic;

namespace Application.Services.Order.MerchantSrv
{
    // زرین‌پال و پارسیان برای همه (و مهمان)؛ درگاه تستی پاستیل فقط برای ادمین اصلی.
    // اتصال پایانه اصلی پارسیان از IP سرور در ۱۴۰۵/۰۹/۰۳ با دریافت توکن موفق بررسی شد.
    public static class MerchantGatewayRules
    {
        private static readonly long[] PublicBanks = { (long)MerchantEnum.zarinpal, (long)MerchantEnum.parsian };
        private static readonly long[] MainAdminBanks = { (long)MerchantEnum.zarinpal, (long)MerchantEnum.parsian, (long)MerchantEnum.pastilTest };

        // فقط «ادمین اصلی» (SuperAdminIdentity)؛ بقیه‌ی مدیرها (RoleId = 2) درگاه تستی نمی‌گیرند.
        public static bool IsMainAdmin(CurrentUserDto user) =>
            user != null && user.IsSuperAdmin;

        public static IReadOnlyCollection<long> AllowedBankIds(CurrentUserDto user) =>
            IsMainAdmin(user) ? MainAdminBanks : PublicBanks;
    }
}
