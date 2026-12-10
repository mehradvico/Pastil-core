using Application.Services.AgencySrvs.AgencySrv.Dto;

namespace Application.Services.ProductSrvs.StoreSrv.Dto
{
    public class StoreAdminVDto : StoreVDto
    {
        public AgencyOwnerVDto Owner { get; set; }
    }
}
