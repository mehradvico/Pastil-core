using Entities.Entities.CommonField;
using System;

namespace Entities.Entities.ShippingField
{
    public class ShippingSlot : Id_Field
    {
        /// <summary>روز هفته (System.DayOfWeek: یکشنبه = 0 ... شنبه = 6).</summary>
        public DayOfWeek DayOfWeek { get; set; }

        /// <summary>شروع بازه به وقت تهران.</summary>
        public TimeSpan StartTime { get; set; }

        /// <summary>پایان بازه به وقت تهران.</summary>
        public TimeSpan EndTime { get; set; }

        /// <summary>حداکثر تعداد مرسوله‌ی پرداخت‌شده برای این بازه در هر تاریخ.</summary>
        public int Capacity { get; set; }

        public bool Active { get; set; } = true;
        public bool Deleted { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }
}
