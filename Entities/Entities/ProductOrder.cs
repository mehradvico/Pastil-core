using Entities.Entities.Security;
using System;
using System.Collections.Generic;

namespace Entities.Entities
{
    public class ProductOrder
    {
        public string Id { get; set; }
        public string OrderCode { get; set; }
        /// <summary>پیامک «تحویل پست داده شد» فقط یک‌بار برای هر سفارش.</summary>
        public System.DateTime? PostShippedNotifiedAtUtc { get; set; }
        /// <summary>پوش «آیا سفارش را تحویل گرفتید؟» (راس پایان بازه‌ی تحویل میاره) فقط یک‌بار برای هر سفارش.</summary>
        public System.DateTime? ReceiptAskedAtUtc { get; set; }
        public long UserId { get; set; }
        public long? AddressId { get; set; }
        public long PaymentTypeId { get; set; }
        public long ProductOrderStatusId { get; set; }
        public long ProductOrderStateId { get; set; }
        public string ReferralCode { get; set; }
        public double Price { get; set; }
        public double BasePrice { get; set; }
        public double DiscountPrice { get; set; }
        public double WalletPrice { get; set; }
        public double PaymentPrice { get; set; }
        public double SiteShare {  get; set; }
        public double StoreShare { get; set; }
        /// <summary>جمع تخفیفِ سهم پاستیل در این سفارش (هزینه‌ی پاستیل؛ فروشگاه همین مبلغ را از پاستیل «طلب» دارد، یعنی در سهم فروشگاه لحاظ شده).</summary>
        public double PastilFundedAmount { get; set; }
        /// <summary>هزینه تخفیف‌های هر طرف در زمان محاسبه نهایی؛ null برای سفارش‌های قدیمی بدون ثبت تفکیک.</summary>
        public double? SiteFundedDiscount { get; set; }
        public double? ProviderFundedDiscount { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(5,2)")]
        public decimal? RebateSiteFundedPercent { get; set; }
        public System.DateTime CreateDate { get; set; }
        public string UserDescription { get; set; }
        public string AdminDescription { get; set; }
        public string StateDescription { get; set; }
        public bool IsPaid { get; set; }
        public bool Deleted { get; set; }
        public long? RebateId { get; set; }
        public double RebatePrice { get; set; }
        public long? DeliveryTypeId { get; set; }
        public double DeliveryPrice { get; set; }
        public string TrackingCode { get; set; }
        public DateTime? CancelRequestDate { get; set; }
        /// <summary>لحظه‌ی لغو سفارش (حالت «لغو شده»)؛ null برای لغوهای قدیمی که قبل از ثبت این ستون انجام شده‌اند.</summary>
        public DateTime? CancelledDate { get; set; }
        /// <summary>عامل لغو: 1 = ادمین، 2 = فروشگاه (OrderAdjustActor)؛ null = نامشخص (لغوهای قدیمی).</summary>
        public int? CancelledByActor { get; set; }
        /// <summary>اگر فروشگاه لغو کرده، شناسه‌ی آن فروشگاه.</summary>
        public long? CancelledStoreId { get; set; }
        /// <summary>اولین لحظه‌ای که وضعیت سفارش «در حال پردازش» شد (تأیید/آماده‌سازی توسط فروشگاه یا ادمین).</summary>
        public DateTime? ProcessingDate { get; set; }
        public string ParentOrderId { get; set; }
        public string ChildOrderId { get; set; }
        public bool Permitted { get; set; }
        public long? ClubFreeDeliveryBenefitId { get; set; }
        public double ClubDeliveryDiscount { get; set; }
        public double PastilDeliveryDiscount { get; set; }

        public DateTime? ReserveDate { get; set; }
        // تحویل‌گیری: نهایی‌شدن سفارش دست خود «کاربر» است (نه فروشگاه/ادمین). null = هنوز پاسخ نداده؛ true = تحویل گرفتم (وضعیت سفارش همان لحظه «تحویل داده شد» می‌شود)؛
        // false = تحویل نگرفتم (وضعیت در «ارسال‌شده» می‌ماند تا فروشگاه/ادمین پیگیری کنند؛ کاربر تا نهایی‌شدن می‌تواند پاسخش را عوض کند).
        public bool? UserReceived { get; set; }
        public DateTime? UserReceivedDate { get; set; }
        public string UserReceiveNote { get; set; }
        // true = «تحویل گرفتم» را سیستم خودکار ثبت کرد (کاربر ۷ روز بعد از ارسال هیچ پاسخی نداد)
        public bool UserReceivedAuto { get; set; }
        // لحظه‌ای که وضعیت سفارش «ارسال شده» شد؛ مبنای تأیید خودکار ۷ روزه (null برای سفارش‌های قدیمی تا job اولین‌بار آن‌ها را مهر کند)
        public DateTime? SentDate { get; set; }
        public Rebate Rebate { get; set; }
        public User User { get; set; }
        public Address Address { get; set; }
        public Code DeliveryType { get; set; }
        public Code PaymentType { get; set; }
        public Code ProductOrderStatus { get; set; }
        public Code ProductOrderState { get; set; }
        public ICollection<ProductOrderStore> ProductOrderStores { get; set; }
        public ICollection<Payment> Payments { get; set; }
        public Wallet Wallet { get; set; }
        public PastilClubField.ClubFreeDeliveryBenefit ClubFreeDeliveryBenefit { get; set; }

    }
}
