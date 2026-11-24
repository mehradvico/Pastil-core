using Application.Common.Dto.Field;

namespace Application.Services.ServiceCatalogSrvs.ExpertiseSrv.Dto
{
    public class ExpertiseDto : Name_FieldDto
    {
        public int Priority { get; set; }
        public bool Active { get; set; }
        public long? ProviderRoleId { get; set; }
    }
}
