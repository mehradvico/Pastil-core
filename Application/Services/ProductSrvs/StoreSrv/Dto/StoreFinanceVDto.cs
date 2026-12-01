using Application.Common.Dto.Field;
using Application.Services.Filing.PictureSrv.Dto;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.ProductSrvs.StoreSrv.Dto
{
    public class StoreFinanceVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        /// <summary>ارائه‌دهنده‌ی صاحب فروشگاه؛ تسویه و حسابداری روی ارائه‌دهنده است.</summary>
        public long? ProviderId { get; set; }
        public string Mobile { get; set; }
        public decimal CommissionPercent { get; set; }
        public bool HasCommission { get; set; }
        public int OrderCount { get; set; }
    }
}
