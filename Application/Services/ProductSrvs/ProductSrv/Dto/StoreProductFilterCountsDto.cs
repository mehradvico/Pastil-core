namespace Application.Services.ProductSrvs.ProductSrv.Dto
{
    public class StoreProductFilterCountDto
    {
        public int All { get; set; }
        public int Yes { get; set; }
        public int No { get; set; }
    }

    public class StoreProductFilterCountsDto
    {
        // Each count respects search and the other filters, excluding its own selection.
        public StoreProductFilterCountDto Picture { get; set; }
        public StoreProductFilterCountDto Available { get; set; }
        public StoreProductFilterCountDto Price { get; set; }
        public StoreProductFilterCountDto Stock { get; set; }
    }

    public class StoreProductOfferSummaryDto
    {
        public bool IsAvailable { get; set; }
        public bool HasPrice { get; set; }
        public bool HasStock { get; set; }
        public long Price { get; set; }
        public long BasePrice { get; set; }
        public long Quantity { get; set; }
    }
}
