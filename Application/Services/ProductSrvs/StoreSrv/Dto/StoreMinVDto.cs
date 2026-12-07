using Application.Common.Dto.Field;
using Application.Services.Filing.PictureSrv.Dto;

namespace Application.Services.ProductSrvs.StoreSrv.Dto
{
    public class StoreMinVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long StoreId { get; set; }
        public int MaxDiscountPercent { get; set; }
        public double RateAvg { get; set; }
        public int RateCount { get; set; }
        /// <summary>در پاسخ عرضهٔ عمومی محصول، مجوز لحظه‌ای نشان اکسپرس برای همین عرضه.</summary>
        public bool ExpressShippingEnabled { get; set; }
        public PictureVDto Picture { get; set; }
    }
}
