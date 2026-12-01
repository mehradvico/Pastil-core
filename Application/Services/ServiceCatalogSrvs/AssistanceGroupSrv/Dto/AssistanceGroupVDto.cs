using Application.Common.Dto.Field;

namespace Application.Services.ServiceCatalogSrvs.AssistanceGroupSrv.Dto
{
    public class AssistanceGroupVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public int Priority { get; set; }
        public bool Active { get; set; }
    }
}
