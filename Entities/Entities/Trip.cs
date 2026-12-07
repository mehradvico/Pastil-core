using Entities.Entities.CommonField;
using Entities.Entities.LocationField;
using Entities.Entities.PansionField;
using Entities.Entities.PetResanServiceField;
using Entities.Entities.SchoolField;
using Entities.Entities.GroomerField;
using Entities.Entities.Security;
using NetTopologySuite.Geometries;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;

namespace Entities.Entities
{
    public class Trip : Id_Field
    {
        public string ReserveCode { get; private set; }
        public Point Origin { get; set; }
        public Point Destination { get; set; }
        public Point SecondDestination { get; set; }
        public long RouteLength { get; set; }
        public long? FromCityId { get; set; }
        public bool RoundTrip { get; set; }
        public string FromAddress { get; set; }
        public string ToAddress { get; set; }
        public long? DriverId { get; set; }
        public double Price { get; set; }
        public string UserDetail { get; set; }
        public string UserComment { get; set; }
        public int UserRate { get; set; }
        public string ConnectionId { get; set; }
        public string UserToken { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? TripStartDateTime { get; set; }
        public bool IsOnline { get; set; }
        public long DriverStatusId { get; set; }
        public long TripStatusId { get; set; }
        public bool IsPaid { get; set; }
        public DateTime? ManualPayDate { get; set; }
        public long? UserPetId { get; set; }
        public long UserId { get; set; }
        public long? TripStopId { get; set; }
        // مدت توقف در مسیر به دقیقه - قیمتش با نرخ هر دقیقه‌ی PriceCalculation.StopPrice
        // (بر اساس ساعت شروع سفر) ضرب و به قیمت کل اضافه می‌شه.
        public int? StopMinutes { get; set; }
        public double DriverShare { get; set; }
        public double SiteShare { get; set; }
        public long? RebateId { get; set; }
        public double RebatePrice { get; set; }
        public double Discount { get; set; }
        public double PaymentPrice { get; set; }
        public bool FromWallet { get; set; }
        public double WalletPrice { get; set; }

        [NotMapped]
        public bool PlatformFunded => (ClinicReserveId.HasValue || CoachReserveId.HasValue || GroomerReserveId.HasValue) &&
            Price > 0 && PaymentPrice == 0 && Discount == Price;

        // پیشرفت ریز سفر (TripProgressStageEnum) — مستقل از TripStatusId، فقط برای وضعیت Accepted معنا دارد.
        public int ProgressStageId { get; set; }
        // برای سفر رفت‌وبرگشت: بعد از ArrivedDestination، اگر RoundTrip=true، این true می‌شود و
        // ProgressStageId دوباره از EnRouteOrigin شروع می‌شود (این‌بار با مبدا/مقصد جابه‌جا‌شده).
        public bool IsReturnLeg { get; set; }
        public DateTime? ProgressUpdateDate { get; set; }

        // اتصال به رزرو کلینیک/نماینده (فقط برای سفرهای «رزرو هم‌زمان»، حالت دو پت‌رسان)
        public long? ClinicReserveId { get; set; }
        // اتصال به رزرو پانسیون (فقط برای سفرهای «رزرو هم‌زمان» با هتل/مهد پانسیون)
        public long? PansionReserveId { get; set; }
        // اتصال به ثبت نام مدرسه (تحویل پت برای اولین جلسه حضوری)
        public long? SchoolReserveId { get; set; }
        // اتصال به نوبت آرایشگاه برای سفر پت‌رسان.
        public long? GroomerReserveId { get; set; }
        // اتصال به رزرو مربی (پانسیون آموزشی در مرکز) برای سفر پت‌رسان.
        public long? CoachReserveId { get; set; }
        // این سفر همراه پرداخت رزرو فعال می‌شود. ممکن است هزینهٔ سفر را پاستیل پوشش دهد.
        // تا وقتی IsPaid نشده، سفر به راننده‌ها نمایش داده نمی‌شود و هیچ jobی سراغش نمی‌رود.
        public bool PaidWithReserve { get; set; }
        // اتصال به یک ردیف برنامه‌ی هفتگیِ «سرویس پت‌رسان» — این Trip به‌صورت خودکار از آن زاییده شده
        public long? PetResanServiceScheduleId { get; set; }
        public int? ScheduledLeadMinutes { get; set; }
        public DateTime? ScheduledDepartureAt { get; set; }
        public bool OwnerRidesAlong { get; set; }
        public bool ScheduledDispatched { get; set; }
        // دسته‌ی «۳۰ دقیقه مانده به حرکت» - پوش یادآوری به راننده فقط یک‌بار ارسال می‌شود (SendUpcomingTripReminderPushAsync).
        public DateTime? DriverReminderSentDate { get; set; }

        // لغو سفر — چه کسی لغو کرد (TripCancelInitiatorEnum، Code-backed نیست، مثل ProgressStageId)، دلیل (Code-backed، قابل مدیریت در پنل) و توضیح آزاد.
        public int? CancelInitiatorId { get; set; }
        public long? CancelReasonCodeId { get; set; }
        public string CancelReasonDetail { get; set; }

        // نوع خودروی درخواستی کاربر (سواری/وانت) - Code از همون CodeGroup «نوع
        // خودرو»ی Driver.VehicleTypeId؛ Broadcast و لیست سفرهای در دسترس راننده
        // فقط با این مقدار مچ می‌شن (null یعنی فرقی نداره، هر دو نوع می‌بینن).
        public long? VehicleTypeId { get; set; }

        // وقتی کاربر بعد از لغوشدن سفر توسط راننده دوباره درخواست می‌دهد، سفر جدید به سفر لغوشده‌ی قبلی وصل می‌شود
        // تا راننده‌ای که قبلاً آن را رد/لغو کرده دوباره در لیستش نبیندش.
        public long? PreviousTripId { get; set; }

        public Code DriverStatus { get; set; }
        public Code TripStatus { get; set; }
        public Code CancelReasonCode { get; set; }
        public Code VehicleType { get; set; }
        public Trip PreviousTrip { get; set; }
        public UserPet UserPet { get; set; }
        public Driver Driver { get; set; }
        public City FromCity { get; set; }
        public TripStop TripStop { get; set; }
        public Rebate Rebate { get; set; }
        public Wallet Wallet { get; set; }
        public User User { get; set; }
        public Entities.ClinicField.ClinicReserve ClinicReserve { get; set; }
        public PansionReserve PansionReserve { get; set; }
        public SchoolReserve SchoolReserve { get; set; }
        public GroomerReserve GroomerReserve { get; set; }
        public Entities.CoachField.CoachReserve CoachReserve { get; set; }
        public PetResanServiceSchedule PetResanServiceSchedule { get; set; }
        public ICollection<TripOption> TripOptions { get; set; }
        public ICollection<TripPet> TripPets { get; set; }
    }
}
