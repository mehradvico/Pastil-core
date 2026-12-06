using Application.Common.Enumerable;
using System;
using System.Collections.Generic;

namespace Application.Services.ConsultationSrvs.ConsultationPurchaseSrv.Dto
{
    // ورودی خرید: قیمت را کلاینت نمی‌فرستد؛ فقط پکیج، روش پرداخت و (اختیاری) کد تخفیف
    public class ConsultationPurchaseCreateDto
    {
        public long PackageId { get; set; }
        public bool FromWallet { get; set; }
        public long? MerchantId { get; set; }
        public string RebateCode { get; set; }
        // فقط برای پکیج «قابل رزرو» (Bookable) و الزامی؛ ساعت شروع مشاوره (ساعت سرور/ایران، روی شبکه‌ی ۱۵ دقیقه‌ای، مثلاً 2026-10-03T16:00:00).
        // برای پکیج فوری نادیده گرفته می‌شود.
        public DateTime? ScheduledStart { get; set; }
        // الزامی: پت(های) خود کاربر که مشاوره برایشان است (UserPet.Id؛ ۱ تا ۵، یکتا)
        public List<long> UserPetIds { get; set; }
    }

    // پتی که مشاوره برایش خریده شده (خلاصه برای کاربر)
    public class ConsultationPurchasePetVDto
    {
        public long UserPetId { get; set; }
        public string Name { get; set; }
        // نوع حیوان (سگ، گربه، …)
        public string PetName { get; set; }
        public string PictureUrl { get; set; }
    }

    public class ConsultationPurchaseVDto
    {
        public long Id { get; set; }
        public string PurchaseCode { get; set; }
        // مالک خرید: دقیقاً یکی پر است (نمایندگی قدیمی / کلینیک / مربی)؛ ProviderName نام همان مرکز است
        public long? ProviderId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        public string ProviderName { get; set; }
        // نام پکیج در لحظه‌ی خرید
        public string PackageName { get; set; }
        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public double Price { get; set; }
        public double RebatePrice { get; set; }
        public double PaymentPrice { get; set; }
        public double WalletPrice { get; set; }
        public int Status { get; set; }
        public bool IsChatReservation { get; set; }
        public int ChatReservationRevision { get; set; }
        public bool NeedsAdminAction { get; set; }
        public bool RequiresProviderFirstMessage { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? PaidDate { get; set; }
        public DateTime? StartDeadline { get; set; }
        // رزرو ساعت‌دار (خرید فوری: null)؛ آخرین زمان لغو آزاد = ScheduledStart − ۲ ساعت
        public DateTime? ScheduledStart { get; set; }
        public DateTime? ScheduledEnd { get; set; }
        public DateTime? CancelAllowedUntil { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? ExpireDate { get; set; }
        public long? OnlineSessionId { get; set; }
        public DateTime? CancelDate { get; set; }
        public DateTime? RefundDate { get; set; }
        // ساعت سرور هنگام پاسخ؛ کلاینت شمارش معکوس را با آن هم‌گام می‌کند (نه ساعت دستگاه)
        public DateTime ServerNow { get; set; }
        public int? Rate { get; set; }
        public string ReviewText { get; set; }
        public DateTime? ReviewedAt { get; set; }
        // پت(هایی) که مشاوره برایشان است؛ خریدهای قدیمی‌تر از ۲۰۲۶-۱۰-۲۷ خالی‌اند
        public List<ConsultationPurchasePetVDto> Pets { get; set; } = new();
    }

    public class ConsultationPurchaseReviewDto
    {
        public int Rate { get; set; }
        public string Text { get; set; }
    }
}
