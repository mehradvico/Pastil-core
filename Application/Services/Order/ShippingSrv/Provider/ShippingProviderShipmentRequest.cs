using Entities.Entities.ShippingField;

namespace Application.Services.Order.ShippingSrv.Provider
{
    public class ShippingProviderShipmentRequest
    {
        public string OrderId { get; set; }
        public long StoreId { get; set; }
        public ShippingProviderEnum Provider { get; set; }
        public ShippingPaymentModeEnum PaymentMode { get; set; }
        public string ExternalQuoteId { get; set; }
        public string TraceCode { get; set; }
        public long? OriginCityId { get; set; }
        public long? DestinationCityId { get; set; }
        public string RecipientPostalCode { get; set; }
        public string PickupPostalCode { get; set; }
        public string RecipientName { get; set; }
        public string RecipientMobile { get; set; }
        public string RecipientAddress { get; set; }

        // فیلدهای زیر برای ارائه‌دهنده‌هایی مثل میاره لازم است که علاوه بر آدرس متنی،
        // به مختصات دقیق مبدا/مقصد و مشخصات فروشگاه (به‌عنوان محل تحویل‌گیری) نیاز دارند.
        public string PickupName { get; set; }
        public string PickupPhone { get; set; }
        public string PickupAddress { get; set; }

        /// <summary>شماره‌ی تکی روی قبض/سفر؛ برای میاره باید در بین سفرهای فعال یکتا باشد.</summary>
        public string BillNumber { get; set; }

        /// <summary>URL مطلق تصویر/لوگوی فروشگاه (میاره: pickup.image، الزامی)؛ خالی = تصویر پیش‌فرض تنظیمات</summary>
        public string PickupImageUrl { get; set; }

        /// <summary>ساعتی که پیک باید به فروشگاه برسد (UTC)؛ میاره: pickup.deadline.</summary>
        public System.DateTime? PickupDeadlineUtc { get; set; }
        public System.DateTime? LatestPickupDeadlineUtc { get; set; }

        /// <summary>کد ۵ رقمی تحویل (PoD)؛ پیک بدون این کد از مشتری نمی‌تواند تحویل را ثبت کند.</summary>
        public string DeliveryCode { get; set; }

        /// <summary>سطح boost میاره (اکسپرس)؛ null/۰ = بدون boost</summary>
        public int? BoostLevel { get; set; }
        public double? OriginLatitude { get; set; }
        public double? OriginLongitude { get; set; }
        public double? DestinationLatitude { get; set; }
        public double? DestinationLongitude { get; set; }
    }
}
