using Application.Common.Dto.Field;

namespace Application.Services.ServiceCatalogSrvs.ExpertiseSrv.Dto
{
    public class ExpertiseDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public int Priority { get; set; }
        public bool Active { get; set; }
        public long? ProviderRoleId { get; set; }
    }
}
