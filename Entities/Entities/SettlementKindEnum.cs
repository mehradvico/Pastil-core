namespace Entities.Entities
{
    /// <summary>
    /// استخر تسویه: تسویه برای ارائه‌دهنده است و نمایندگی‌ها و فروشگاه‌هایش جدا تسویه می‌شوند.
    /// ردیف‌های قدیمی (قبل از تسویه‌ی ارائه‌دهنده‌محور) هم با همین مقدار برچسب‌گذاری شده‌اند.
    /// </summary>
    public enum SettlementKindEnum
    {
        Store = 2,
        Groomer = 3,
        Clinic = 4,
        Coach = 5,
        // مدرسه‌های ارائه‌دهنده (School.ProviderId)، جدا از استخر نمایندگی (۲۰۲۶-۱۰-۲۷)
        School = 6,
        // پانسیون‌های ارائه‌دهنده (Pansion.ProviderId)، جدا از استخر نمایندگی (۲۰۲۶-۱۱-۰۳)
        Pansion = 7,
        Consultation = 8,
    }
}
