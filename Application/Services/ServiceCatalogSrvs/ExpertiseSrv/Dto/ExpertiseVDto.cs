using Application.Common.Dto.Field;

namespace Application.Services.ServiceCatalogSrvs.ExpertiseSrv.Dto
{
    public class ExpertiseVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public int Priority { get; set; }
        public bool Active { get; set; }
        public long? ProviderRoleId { get; set; }
        public string ProviderRoleName { get; set; }
        public string ProviderRoleLabel { get; set; }
    }
}
