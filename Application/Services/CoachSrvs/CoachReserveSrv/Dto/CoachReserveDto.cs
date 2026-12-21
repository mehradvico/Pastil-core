using Application.Common.Dto.Input;
using System;
using System.Collections.Generic;

namespace Application.Services.CoachSrvs.CoachReserveSrv.Dto
{
    /// <summary>ورودی ساخت رزرو توسط کاربر. مبلغ‌ها از بدنه پذیرفته نمی‌شوند؛ همه از روی بسته‌ی قیمتی سرور محاسبه می‌شوند.</summary>
    public class CoachReserveInputDto
    {
        public long CoachId { get; set; }
        public long CoachServicePackageId { get; set; }
        public long UserPetId { get; set; }
        /// <summary>بسته‌های اضافه (رزرو چندخدمتی)؛ بسته‌ی اصلی در CoachServicePackageId است. حداکثر ۵ بسته، هر خدمت یک‌بار.</summary>
        public List<long> ExtraPackageIds { get; set; } = new List<long>();
        /// <summary>زمان شروع نوبت. پانسیون آموزشی (Mode=۳۸): زمان تحویل دادن پت به مربی (داخل ساعت کاری)؛ پایان = این زمان + روزِ بسته.</summary>
        public DateTime DoDate { get; set; }
        /// <summary>نحوه‌ی ارائه: ۳۷ آنلاین، ۳۸ پانسیون آموزشی (در مرکز)، ۳۹ در محل مشتری.</summary>
        public int Mode { get; set; }
        /// <summary>فقط برای Mode=۳۹: نشانی متعلق به مشتری و داخل محدوده‌ی مربی.</summary>
        public long? AddressId { get; set; }
        public long? AssigneeUserId { get; set; }
        public string BookerNote { get; set; }
    }

    public class CoachReserveQuoteDto
    {
        public long CoachServicePackageId { get; set; }
        public List<long> PackageIds { get; set; } = new List<long>();
        public int Mode { get; set; }
        public double PackagePrice { get; set; }
        public double Price { get; set; }
        /// <summary>مبلغی که همین حالا آنلاین پرداخت می‌شود (قبل از تخفیف).</summary>
        public double OnlineAmount { get; set; }
        /// <summary>باقی‌مانده که حضوری در مربی پرداخت می‌شود.</summary>
        public double PayAtVenue { get; set; }
        public int DurationMinutes { get; set; }
        /// <summary>مدت اقامت به روز (پانسیون آموزشی: بیشینه‌ی روزِ بسته‌ها).</summary>
        public int? StayDays { get; set; }
        /// <summary>جمع تعداد جلسات بسته‌ها (null اگر هیچ‌کدام نداشته باشند).</summary>
        public int? SessionCount { get; set; }
        /// <summary>پانسیون آموزشی: جمع هزینه‌ی دوره‌ی بسته‌ها (بدون پانسیون).</summary>
        public double? BasePrice { get; set; }
        /// <summary>پانسیون آموزشی: جمع پانسیون روزانه‌ی بسته‌ها.</summary>
        public double? DailyPrice { get; set; }
        /// <summary>پانسیون آموزشی: کل هزینه‌ی پانسیون (روزانه × روز)؛ در مرکز پرداخت می‌شود.</summary>
        public double? BoardingFee { get; set; }
        /// <summary>پانسیون آموزشی: پیش‌پرداخت (همان مبلغ آنلاین قبل از تخفیف).</summary>
        public double? CoursePrePayment { get; set; }
    }

    /// <summary>ظرفیت پانسیون آموزشی مربی (Mode=۳۸) در یک بازه‌ی تاریخ.</summary>
    public class CoachBoardingAvailabilityDto
    {
        /// <summary>ظرفیت پت مقیم مربی؛ ۰ = بدون سقف.</summary>
        public int Capacity { get; set; }
        /// <summary>تعداد روز پانسیون بسته (تعیین‌شده توسط مربی).</summary>
        public int StayDays { get; set; }
        /// <summary>جای خالی هر روز (Available = Capacity − پت‌های مقیم آن روز؛ null = بدون سقف).</summary>
        public List<CoachBoardingDayDto> Days { get; set; } = new List<CoachBoardingDayDto>();
    }

    public class CoachBoardingDayDto
    {
        public DateTime Date { get; set; }
        public int? Available { get; set; }
        /// <summary>می‌شود پانسیون را از این روز شروع کرد؟ (مربی این روز کار می‌کند و در کل روزهای اقامت جا هست.)</summary>
        public bool CanStart { get; set; }
        /// <summary>تاریخ تحویل گرفتن اگر از این روز شروع شود (= Date + StayDays).</summary>
        public DateTime EndDate { get; set; }
        /// <summary>بازه‌های ساعت کاری این روز (برای انتخاب ساعت تحویل دادن پت)؛ خالی = مربی این روز کار نمی‌کند.</summary>
        public List<CoachWorkingWindowDto> Windows { get; set; } = new List<CoachWorkingWindowDto>();
    }

    public class CoachWorkingWindowDto
    {
        /// <summary>HH:mm</summary>
        public string Start { get; set; }
        /// <summary>HH:mm</summary>
        public string End { get; set; }
    }

    public class CoachAvailabilitySlotDto
    {
        /// <summary>HH:mm</summary>
        public string Time { get; set; }
        public DateTime StartDate { get; set; }
        public int Capacity { get; set; }
        public int Available { get; set; }
    }

    public class CoachAvailabilityDto
    {
        public DateTime Date { get; set; }
        public int DurationMinutes { get; set; }
        public List<CoachAvailabilitySlotDto> Slots { get; set; } = new List<CoachAvailabilitySlotDto>();
    }

    public class CoachReserveItemVDto
    {
        public long Id { get; set; }
        public long CoachServiceId { get; set; }
        public string ServiceName { get; set; }
        public long CoachServicePackageId { get; set; }
        public string PackageName { get; set; }
        public double PackagePrice { get; set; }
        public double OnlineAmount { get; set; }
        public int DurationMinutes { get; set; }
        public decimal CommissionPercent { get; set; }
        public double ProviderShare { get; set; }
        public double SiteShare { get; set; }
    }

    public class CoachReserveVDto
    {
        public Application.Services.ReserveRescheduleSrv.PendingRescheduleDto PendingReschedule { get; set; }
        public Application.Services.TripSrv.TripSrv.Dto.LinkedPetResanTripVDto PetResanTrip { get; set; }
        /// <summary>مبلغ رزرو + پت‌رسانِ همراه رزرو (فقط مشتری و ادمین؛ برای مرکز همان مبلغ رزرو است).</summary>
        public double TotalPrice { get; set; }
        public int RescheduleCount { get; set; }
        public DateTime? OriginalDoDate { get; set; }
        public int? StayDays { get; set; }
        public int? SessionCount { get; set; }
        public DateTime? CallStartDate { get; set; }
        public DateTime? CallEndDate { get; set; }
        public List<CoachReserveItemVDto> Items { get; set; } = new List<CoachReserveItemVDto>();
        public long Id { get; set; }
        public string ReserveCode { get; set; }
        public long CoachId { get; set; }
        public string CoachName { get; set; }
        public string CoachPhone { get; set; }
        public string CoachAddress { get; set; }
        public long CoachServiceId { get; set; }
        public string ServiceName { get; set; }
        public long CoachServicePackageId { get; set; }
        public string PackageName { get; set; }
        public string PackagePetSize { get; set; }
        public long BookerId { get; set; }
        public string BookerName { get; set; }
        public string BookerMobile { get; set; }
        public long UserPetId { get; set; }
        public string PetName { get; set; }
        public long? AssigneeUserId { get; set; }
        public string AssigneeName { get; set; }
        public DateTime DoDate { get; set; }
        /// <summary>پایان نوبت؛ پانسیون آموزشی: زمان تحویل گرفتن پت.</summary>
        public DateTime EndDate { get; set; }
        public int DurationMinutes { get; set; }
        /// <summary>پانسیون آموزشی: هزینه‌ی پانسیون روزانه‌ی اسنپ‌شات (پر = رزرو اقامت؛ Price = PackagePrice پایه + DailyPrice × StayDays).</summary>
        public double? DailyPrice { get; set; }
        /// <summary>۳۷ آنلاین، ۳۸ پانسیون آموزشی (در مرکز)، ۳۹ در محل مشتری.</summary>
        public int Mode { get; set; }
        public long? AddressId { get; set; }
        public string AddressValue { get; set; }
        public string BookerNote { get; set; }
        public double PackagePrice { get; set; }
        public double Price { get; set; }
        public double OnlineAmount { get; set; }
        public double PayAtVenue { get; set; }
        public bool FromWallet { get; set; }
        public double WalletPrice { get; set; }
        public long? RebateId { get; set; }
        public bool IsAutomaticDiscount { get; set; }
        public double RebatePrice { get; set; }
        public double PaymentPrice { get; set; }
        public int Status { get; set; }
        public bool IsReserved { get; set; }
        public bool IsCancel { get; set; }
        public string CancelDetail { get; set; }
        public DateTime? CancelDate { get; set; }
        public bool CancelledByBooker { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? PaidDate { get; set; }
        public DateTime? DoneDate { get; set; }
        /// <summary>مبلغ نهایی ثبت‌شده موقع تکمیل؛ برای رزرو تکمیل‌نشده/قدیمی = Price.</summary>
        public double FinalAmount { get; set; }
        /// <summary>مبلغ دریافتی در محل که ارائه‌دهنده ثبت کرد.</summary>
        public double ReceivedAtVenue { get; set; }
        /// <summary>true = باقی‌مانده دریافت نشد و بدهی مشتری شد (DebtAmount).</summary>
        public bool NotReceived { get; set; }
        public string CompleteDetail { get; set; }
        /// <summary>زمان تکمیل (همان DoneDate).</summary>
        public DateTime? CompletedAt { get; set; }
        public double DebtAmount { get; set; }
        /// <summary>زمان تسویه‌ی بدهی (کیف پول، دریافت مستقیم یا صفر کردن ادمین)؛ null = بدهی باز.</summary>
        public DateTime? DebtPaidDate { get; set; }
        public int OwnerDecision { get; set; }
        public DateTime? OwnerDecisionDate { get; set; }
        public string OwnerDecisionReason { get; set; }
        public DateTime? OwnerApprovalDeadline { get; set; }
        /// <summary>فقط برای ادمین/مالک: سهم‌ها بعد از پرداخت.</summary>
        public double ProviderShare { get; set; }
        /// <summary>Final service revenue share, distinct from the online settlement balance.</summary>
        public double FinalProviderShare => CommissionCalculated ? Math.Max(0, FinalAmount - SiteShare) : 0;
        public double FinalSiteShare => CommissionCalculated ? SiteShare : 0;
        public double SettlementBalance => CommissionCalculated ? ProviderShare : 0;
        public bool CommissionCalculated => !HideCommission && Status == 2 && !IsCancel;
        [System.Text.Json.Serialization.JsonIgnore]
        public bool HideCommission { get; set; }

        public double SiteShare { get; set; }
        public decimal CommissionPercent { get; set; }
        public bool Permitted { get; set; }
        /// <summary>کاربر هنوز می‌تواند با لغو رایگان کل مبلغ را پس بگیرد.</summary>
        public bool FreeCancelAvailable { get; set; }
    }

    public class CoachReserveSearchInputDto : BaseInputDto
    {
        public bool? NeedsAdminAction { get; set; }
        public long? BookerId { get; set; }
        public long? CoachId { get; set; }
        public long? ProviderId { get; set; }
        /// <summary>فقط رزروهای مربی‌های این مالک (اپ نماینده).</summary>
        public long? OwnerUserId { get; set; }
        /// <summary>فقط رزروهای سپرده‌شده به این پرسنل (پنل اپراتور؛ سرور پر می‌کند).</summary>
        public long? AssigneeUserId { get; set; }
        /// <summary>true = فقط رزروهایی که هنوز پرسنل ندارند.</summary>
        public bool? Unassigned { get; set; }
        public long? UserPetId { get; set; }
        public int? Status { get; set; }
        public int? OwnerDecision { get; set; }
        public bool? IsCancel { get; set; }
        /// <summary>true = فقط رزروهای پرداخت‌شده (پیش‌فرض ادمین/مالک)؛ false/خالی = همه.</summary>
        public bool? OnlyPaid { get; set; }
        public DateTime? DateFrom { get; set; }
        public DateTime? DateTo { get; set; }
    }

    public class CoachReservePage
    {
        public int PageIndex { get; set; }
        public int PageSize { get; set; }
        public int TotalCount { get; set; }
        public List<CoachReserveVDto> List { get; set; } = new List<CoachReserveVDto>();
    }

    public class CoachReserveRebateCodeDto
    {
        public long Id { get; set; }
        public string RebateCode { get; set; }
    }

    public class CoachReserveWalletDto
    {
        public long Id { get; set; }
        public bool FromWallet { get; set; }
    }

    public class CoachReserveRescheduleDto
    {
        public long Id { get; set; }
        public DateTime NewDoDate { get; set; }
    }

    public class CoachReserveReasonDto
    {
        public long Id { get; set; }
        public string Reason { get; set; }
    }
}
