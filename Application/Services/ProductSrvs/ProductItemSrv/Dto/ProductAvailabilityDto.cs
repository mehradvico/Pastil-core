using System.Collections.Generic;

namespace Application.Services.ProductSrvs.ProductItemSrv.Dto
{
    public class ProductAvailabilityDto
    {
        public bool IsAvailable { get; set; }
        public bool HasStoreImage { get; set; }
        public List<ProductUnavailableReasonDto> Reasons { get; set; } = new();
    }

    public class ProductUnavailableReasonDto
    {
        public string Code { get; set; }
        public string Message { get; set; }
    }
}
