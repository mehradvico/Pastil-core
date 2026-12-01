using Application.Common.Dto.Field;

namespace Application.Services.ProductSrvs.VarietyItemSrv.Dto
{
    public class VarietyItemVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }


        public string Label { get; set; }
        public long VarietyId { get; set; }
        public string VarietyName { get; set; }

    }
}
