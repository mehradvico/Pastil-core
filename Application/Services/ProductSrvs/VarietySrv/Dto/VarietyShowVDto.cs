using Application.Common.Dto.Field;

namespace Application.Services.ProductSrvs.VarietySrv.Dto
{
    public class VarietyShowVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string Description { get; set; }
        public string Label { get; set; }

    }
}
