using Entities.Entities.CommonField;
using System;

namespace Entities.Entities
{
    // (طراحی: backend/Docs/ONLINE_CONSULTATION_PACKAGES_FA.md). هر کلینیک زیر هر کانال هر تعداد پکیج می‌تواند داشته باشد.
    public class ConsultationPackage : Id_Field
    {
        public long? ProviderId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        // مقدار OnlineSessionChannelEnum (۱ چت، ۲ تماس درون‌برنامه، ۳ تماس تصویری، ۴ تماس تلفنی)
        public int ChannelId { get; set; }
        // یکی از مدت‌های ثابت (ConsultationRules.AllowedDurations)
        public int DurationMinutes { get; set; }
        // نام پکیج که کاربر می‌بیند (الزامی)، توضیح کوتاه و تصویر اختیاری، و ترتیب نمایش زیر هر کانال
        public string Name { get; set; }
        public string Description { get; set; }
        public long? PictureId { get; set; }
        public int SortOrder { get; set; }
        public double Price { get; set; }
        // درصد سهم سایت از هر خرید این پکیج (فقط ادمین از حسابداری نماینده تنظیم می‌کند؛ پیش‌فرض ۰ = همه‌ی مبلغ سهم کلینیک)
        public decimal CommissionPercent { get; set; }
        // true = «قابل رزرو»: کاربر هنگام خرید ساعت انتخاب می‌کند (ConsultationAvailability) و مشاوره در همان ساعت انجام می‌شود.
        // false = رفتار قبلی: خرید فوری و شروع توسط نماینده.
        public bool Bookable { get; set; }
        public bool Active { get; set; }
        public bool Approved { get; set; }
        public bool Deleted { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? UpdateDate { get; set; }

        public ProviderField.Provider Provider { get; set; }
        public ClinicField.Clinic Clinic { get; set; }
        public CoachField.Coach Coach { get; set; }
        public Picture Picture { get; set; }
    }
}
