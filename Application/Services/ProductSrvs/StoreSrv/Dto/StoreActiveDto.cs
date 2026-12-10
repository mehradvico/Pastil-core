using System.ComponentModel.DataAnnotations;

namespace Application.Services.ProductSrvs.StoreSrv.Dto
{
    public class StoreActiveDto
    {
        [Required]
        public bool? Active { get; set; }
    }
}
