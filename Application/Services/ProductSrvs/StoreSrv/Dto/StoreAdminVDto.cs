using Application.Services.AgencySrvs.AgencySrv.Dto;

namespace Application.Services.ProductSrvs.StoreSrv.Dto
{
    public class StoreAdminVDto : StoreVDto
    {
        public AgencyOwnerVDto Owner { get; set; }
        public bool VeterinaryImportEnabled { get; set; }
    }
}
