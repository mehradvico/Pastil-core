using Application.Common.Dto.Field;

namespace Application.Services.ProductSrvs.FeatureItemSrv.Dto
{
    public class ProductFeatureValueDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long ProductId { get; set; }
        public long? FeatureItemId { get; set; }
        public long FeatureId { get; set; }

    }
}
