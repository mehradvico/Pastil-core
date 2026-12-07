using Entities.Entities.CommonField;
using System;

namespace Entities.Entities.ShippingField
{
    /// <summary>
    /// ساعت کاری هفتگی فروشگاه (یک بازه برای هر روز، به وقت تهران).
    /// بازهٔ پذیرش اکسپرس یک ساعت جلوتر از ساعت ثبت‌شده آغاز می‌شود و یک ساعت جلوتر پایان می‌یابد.
    /// </summary>
    public class StoreWorkingHour : Id_Field
    {
        public long StoreId { get; set; }

        /// <summary>روز هفته (System.DayOfWeek: یکشنبه = 0 ... شنبه = 6).</summary>
        public DayOfWeek DayOfWeek { get; set; }

        public TimeSpan OpenTime { get; set; }
        public TimeSpan CloseTime { get; set; }

        public Store Store { get; set; }
    }
}
