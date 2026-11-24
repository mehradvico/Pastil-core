using Application.Common.Dto.Field;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.SettlementSrv.Dto
{
    public class SettlementDto : Id_FieldDto
    {
        /// <summary>ارائه‌دهنده‌ی دریافت‌کننده؛ در ثبت تسویه‌ی جدید الزامی است.</summary>
        public long? ProviderId { get; set; }
        /// <summary>استخر تسویه: Store=2، Groomer=3، Clinic=4، Coach=5، School=6، Pansion=7، Consultation=8. مقدار ۱ بازنشسته است.</summary>
        public Entities.Entities.SettlementKindEnum? Kind { get; set; }
        /// <summary>منسوخ: ثبت تسویه با StoreId پذیرفته نمی‌شود؛ فقط برای خواندن ردیف‌های قدیمی.</summary>
        public long? StoreId { get; set; }
        public long UserBankCardId { get; set; }
        public string TrackingCode { get; set; }
        /// <summary>اثر انگشت ریز مواردِ پیش‌نمایش؛ تغییر هویت یا سهم هر مورد باعث رد و بازخوانی پیش‌نمایش می‌شود.</summary>
        public string PreviewToken { get; set; }
    }
}
