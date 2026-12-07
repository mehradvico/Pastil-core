using System;

namespace Application.Services.Accounting.UserTokenSrv
{
    /// <summary>
    /// مهلت پاسخ به تکرار تمدید قدیمی و مهلت قبول درخواست‌های دسترسی در راه، سیاست‌های مستقلی هستند.
    /// </summary>
    public static class TokenRotationPolicy
    {
        public static readonly TimeSpan AccessGracePeriod = TimeSpan.FromSeconds(15);
        public static readonly TimeSpan RefreshGracePeriod = TimeSpan.FromSeconds(60);
    }
}
