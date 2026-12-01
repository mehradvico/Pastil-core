using Application.Common.Dto.Field;

namespace Application.Services.ProductSrvs.FeatureSrv.Dto
{
    public class FeatureItemVDto : FullName_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long FeatureId { get; set; }
    }
}
