using Application.Common.Dto.Field;

namespace Application.Services.ProductSrvs.FeatureItemSrv.Dto
{
    public class FeatureItemDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long FeatureId { get; set; }
        public int Priority { get; set; }
    }
}
