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
        /// <summary>ProviderNet=9 برای ثبت تسویهٔ تجمیعی. نوع بخش برای ثبت قدیمیِ تک‌بخشی پشتیبانی می‌شود.</summary>
        public Entities.Entities.SettlementKindEnum? Kind { get; set; }
        /// <summary>منسوخ: ثبت تسویه با StoreId پذیرفته نمی‌شود؛ فقط برای خواندن ردیف‌های قدیمی.</summary>
        public long? StoreId { get; set; }
        public long UserBankCardId { get; set; }
        public string TrackingCode { get; set; }
        /// <summary>اثر انگشت ریز مواردِ پیش‌نمایش؛ تغییر هویت یا سهم هر مورد باعث رد و بازخوانی پیش‌نمایش می‌شود.</summary>
        public string PreviewToken { get; set; }
    }
}
