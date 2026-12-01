using Application.Common.Enumerable;
using Application.Services.Dto;
using Application.Services.Order.PaymentGatewaySrv.Dto;
using Application.Services.Order.PaymentSrv;
using System.Collections.Generic;

namespace Application.Services.Order.MerchantSrv
{
    // زرین‌پال و پارسیان برای همه (و مهمان)؛ درگاه تستی پاستیل فقط برای ادمین اصلی.
    // اتصال پایانه اصلی پارسیان از IP سرور در ۱۴۰۵/۰۹/۰۳ با دریافت توکن موفق بررسی شد.
    public static class MerchantGatewayRules
    {
        public static bool IsPublicBank(long bankId) =>
            bankId == (long)MerchantEnum.parsian || bankId == (long)MerchantEnum.zarinpal;

        public static bool ShouldFallbackToZarinpal(long bankId, double amount, GatewayStartResultDto result) =>
            bankId == (long)MerchantEnum.parsian && !result.IsSuccess && result.IsUnavailable &&
            amount >= PaymentAmountHelper.MinimumGatewayAmount;

        private static readonly long[] PublicBanks = { (long)MerchantEnum.parsian, (long)MerchantEnum.zarinpal };
        private static readonly long[] MainAdminBanks = { (long)MerchantEnum.parsian, (long)MerchantEnum.zarinpal, (long)MerchantEnum.pastilTest };

        // فقط «ادمین اصلی» (SuperAdminIdentity)؛ بقیه‌ی مدیرها (RoleId = 2) درگاه تستی نمی‌گیرند.
        public static bool IsMainAdmin(CurrentUserDto user) =>
            user != null && user.IsSuperAdmin;

        public static IReadOnlyCollection<long> AllowedBankIds(CurrentUserDto user) =>
            IsMainAdmin(user) ? MainAdminBanks : PublicBanks;
    }
}
