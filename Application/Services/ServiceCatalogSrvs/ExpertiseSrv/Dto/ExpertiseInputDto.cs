using Application.Common.Dto.Input;

namespace Application.Services.ServiceCatalogSrvs.ExpertiseSrv.Dto
{
    public class ExpertiseInputDto : BaseInputDto
    {
        public long? ProviderRoleId { get; set; }
        public string ProviderRole { get; set; }
    }
}
