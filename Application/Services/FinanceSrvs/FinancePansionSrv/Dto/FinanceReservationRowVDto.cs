using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.FinancePansionSrv.Dto
{
    public class FinanceReservationRowVDto
    {
        public DateTime? CompletedAt { get; set; }
        public string ReserveId { get; set; }
        public string ReserveCode { get; set; }
        public string BookerFullName { get; set; }
        public double ServiceAmount { get; set; }
        public double FinalProviderShare { get; set; }
        public double PaymentPrice { get; set; }
        public decimal CommissionPercent { get; set; }
        public double ProviderShare { get; set; }
        public double SiteShare { get; set; }
        public string StatusLabel { get; set; }
        public bool IsPansion { get; set; }
        // true وقتی این ردیف یک «مشاوره آنلاین» (پکیج کانال × مدت) است؛ ReserveId در این حالت شناسه‌ی خرید مشاوره است
        public bool IsConsultation { get; set; }
        // true وقتی ردیف «ثبت‌نام دوره‌ی مدرسه» است؛ PackageName نام دوره است
        public bool IsSchool { get; set; }
        public string PackageName { get; set; }
        public int DurationMinutes { get; set; }
        // مبلغ سفر پت‌رسانِ متصل (اگر بود)؛ کاملاً جدا از PaymentPrice پرداخت و حساب می‌شود — فقط برای نمایش کنار هم
        public bool HasPetResan { get; set; }
        public double PetResanPrice { get; set; }
        public int ChannelId { get; set; }
        public bool Permitted { get; set; }
    }
}
