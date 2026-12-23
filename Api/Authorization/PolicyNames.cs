namespace Api.Authorization
{
    public static class PolicyNames
    {
        /// <summary>
        /// نقش ادمین اصلی یا عادی برای گروهی از عملیات مدیریتی که مجوز همان عملیات را هم بررسی می‌کنند.
        /// </summary>
        public const string AdminOnly = "AdminOnly";

        /// <summary>
        /// فقط «ادمین اصلی» (SuperAdminIdentity، نشانه‌ی تأییدشده‌ی OnTokenValidatedService): نقش‌ها و مجوزها (ارتقای دسترسی)، مانیتورینگ،
        /// کیف پول/مرچنت و داده‌های محرمانه (خاطرات پت‌ها، چت‌های خصوصی). مجوز RolePermission و نقش «مدیر» این policy را باز نمی‌کند.
        /// </summary>
        public const string SuperAdminOnly = "SuperAdminOnly";

        /// <summary>
        /// مجوز ثبت‌شدهٔ عملیات جاری در نشست احرازهویت‌شدهٔ ادمین.
        /// </summary>
        public const string AdminArea = "AdminArea";

        public const string AreaMemberPrefix = "AreaMember:";

        public static string AreaMember(string area) => AreaMemberPrefix + area;
    }
}
