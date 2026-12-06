using Entities.Entities.CommonField;
using Entities.Entities.Security;
using System;

namespace Entities.Entities
{
    // خرید یک پکیج مشاوره توسط کاربر. قیمت/کانال/مدت در لحظه‌ی خرید کپی می‌شوند (تغییر بعدی پکیج اثری ندارد).
    // وضعیت: ConsultationPurchaseStatusEnum. پنجره‌ی زمانی از لحظه‌ی «شروع» نماینده (StartDate) تا ExpireDate است.
    public class ConsultationPurchase : Id_Field
    {
        public string PurchaseCode { get; set; }
        public long UserId { get; set; }
        public long ConsultationPackageId { get; set; }
        public long? ProviderId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }

        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        // نام پکیج در لحظه‌ی خرید (تغییر یا حذف بعدی پکیج روی گزارش اثر ندارد)
        public string PackageName { get; set; }
        // قیمت پکیج در لحظه‌ی خرید (قبل از تخفیف)
        public double Price { get; set; }

        public int Status { get; set; }

        // فقط خریدهای جدید چت مربی/کلینیک: مهلت یک ساعت برای اولین پیام، سپس رسیدگی ادمین.
        public bool IsChatReservation { get; set; }
        // با انتقال ادمین زیاد می‌شود؛ کنترل همزمانی و کلید اعلان هر دور تخصیص.
        public int ChatReservationRevision { get; set; }

        // ---- پرداخت
        public bool FromWallet { get; set; }
        public double WalletPrice { get; set; }
        public double PaymentPrice { get; set; }
        public long? RebateId { get; set; }
        public double RebatePrice { get; set; }
        public double Discount { get; set; }
        public long? PaymentId { get; set; }
        public DateTime? PaidDate { get; set; }

        // ---- سهم درآمد: CommissionPercent لحظه‌ی خرید از پکیج کپی می‌شود (تغییر بعدی درصد اثری ندارد)
        // و موقع پرداخت: SiteShare = PaymentPrice × درصد، ProviderShare = باقی‌مانده
        public decimal CommissionPercent { get; set; }
        public double ProviderShare { get; set; }
        public double SiteShare { get; set; }
        // true وقتی این خرید (بعد از تکمیل) داخل یک تسویه‌ی نماینده آمده است (مثل Permitted در رزرو)
        public bool Permitted { get; set; }

        // ---- رزرو ساعت‌دار (فقط برای پکیج Bookable؛ در خرید فوری null است)
        // ScheduledEnd = ScheduledStart + DurationMinutes؛ برای شمارش هم‌پوشانی اسلات ذخیره می‌شود
        public DateTime? ScheduledStart { get; set; }
        public DateTime? ScheduledEnd { get; set; }

        // ---- شروع و پنجره‌ی زمانی
        public DateTime? StartDeadline { get; set; }
        public long? AgentUserId { get; set; }
        public long? OnlineSessionId { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? ExpireDate { get; set; }

        // ---- لغو / بازپرداخت
        public DateTime? CancelDate { get; set; }
        public string CancelReason { get; set; }
        public DateTime? RefundDate { get; set; }

        // ---- نظر کاربر (فقط بعد از Status=Completed، یک‌بار)
        public int? Rate { get; set; }
        public string ReviewText { get; set; }
        public DateTime? ReviewedAt { get; set; }

        public DateTime CreateDate { get; set; }

        public User User { get; set; }
        public User AgentUser { get; set; }
        public ProviderField.Provider Provider { get; set; }
        public ClinicField.Clinic Clinic { get; set; }
        public CoachField.Coach Coach { get; set; }
        public ConsultationPackage ConsultationPackage { get; set; }
        public OnlineSession OnlineSession { get; set; }
        public Rebate Rebate { get; set; }
        // پت‌های این مشاوره (حداقل یکی برای خریدهای جدید)
        public System.Collections.Generic.ICollection<ConsultationPurchasePet> Pets { get; set; }
    }
}
