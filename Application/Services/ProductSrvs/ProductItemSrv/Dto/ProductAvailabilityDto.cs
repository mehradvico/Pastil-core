using System.Collections.Generic;

namespace Application.Services.ProductSrvs.ProductItemSrv.Dto
{
    // Read-only response fields. Never use client-supplied values to decide availability.
    public class ProductAvailabilityDto
    {
        public bool IsAvailable { get; set; }
        // Compatibility field: catalog or seller image exists; informational, never a sales restriction.
        public bool HasStoreImage { get; set; }
        public List<ProductUnavailableReasonDto> Reasons { get; set; } = new();
    }

    public class ProductUnavailableReasonDto
    {
        public string Code { get; set; }
        public string Message { get; set; }
    }
}
