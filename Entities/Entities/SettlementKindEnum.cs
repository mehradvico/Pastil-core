namespace Entities.Entities
{
    /// <summary>
    /// بخش فعالیت یا تسویهٔ تجمیعیِ چند بخش یک ارائه‌دهنده.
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
        ProviderNet = 9,
    }
}
