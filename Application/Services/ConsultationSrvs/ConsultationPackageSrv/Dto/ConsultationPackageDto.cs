using Application.Services.Filing.PictureSrv.Dto;

namespace Application.Services.ConsultationSrvs.ConsultationPackageSrv.Dto
{
    // یک پکیج مشاوره‌ی نام‌دار. Id=0 در ورودی یعنی «ایجاد»؛ Id>0 یعنی «ویرایش».
    public class ConsultationPackageItemDto
    {
        /// <summary>Server-managed row modification time for cache revalidation.</summary>
        public System.DateTime? UpdateDate { get; set; }

        public long Id { get; set; }
        // مقدار OnlineSessionChannelEnum (۱ چت، ۲ تماس درون‌برنامه، ۳ تماس تصویری، ۴ تماس تلفنی)
        public int ChannelId { get; set; }
        // یکی از مدت‌های ثابت ConsultationRules.AllowedDurations
        public int DurationMinutes { get; set; }
        public double Price { get; set; }
        public bool Active { get; set; }
        // فقط خواندنی برای نماینده؛ با PUT Admin/ConsultationVenue/{kind}/{venueId}/Packages/Approve عوض می‌شود
        public bool Approved { get; set; }
        // «قابل رزرو»: true ⇒ کاربر هنگام خرید ساعت انتخاب می‌کند (بازه‌های کاری: /api/Provider/ConsultationAvailability).
        // در ورودی null یعنی «تغییر نده» (ویرایش) / false (ساخت)؛ در خروجی همیشه true/false است.
        public bool? Bookable { get; set; }
        // نام پکیج (الزامی، ۲ تا ۱۰۰ کاراکتر)، توضیح اختیاری (تا ۵۰۰ کاراکتر)
        public string Name { get; set; }
        public string Description { get; set; }
        // شناسه‌ی تصویر آپلود‌شده (اختیاری)
        public long? PictureId { get; set; }
        // فقط در خروجی
        public PictureVDto Picture { get; set; }
        public int SortOrder { get; set; }
    }

    // نمای عمومی برای کاربر: فقط پکیج‌های فعال با قیمت مثبت
    public class ConsultationPackagePublicVDto
    {
        // رزرو صف چت مستقل از آنلاین‌بودن؛ Bookable خروجی در این حالت false است.
        public bool IsChatReservation { get; set; }
        public int? ResponseDeadlineMinutes { get; set; }
        /// <summary>Server-managed row modification time for cache revalidation.</summary>
        public System.DateTime? UpdateDate { get; set; }

        public long Id { get; set; }
        // مالک پکیج: دقیقاً یکی پر است (نمایندگی قدیمی / کلینیک / مربی)
        public long? ProviderId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public double Price { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public PictureVDto Picture { get; set; }
        public int SortOrder { get; set; }
        // true اگر همین الان حداقل یک نفر از تیم کلینیک «آنلاینم» را زده باشد (چراغ سبز مشاوره)
        public bool ProviderOnline { get; set; }
        // true ⇒ باید برای خرید ساعت انتخاب شود (GET /api/EndUser/ConsultationBooking/Days و /Slots) و ScheduledStart در خرید ارسال شود
        public bool Bookable { get; set; }
    }
}
