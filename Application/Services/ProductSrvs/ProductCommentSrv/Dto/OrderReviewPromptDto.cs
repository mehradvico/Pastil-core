using System.Collections.Generic;

namespace Application.Services.ProductSrvs.ProductCommentSrv.Dto
{
    public class OrderReviewPromptDto
    {
        public string OrderId { get; set; }
        public string OrderCode { get; set; }
        public List<OrderReviewProductDto> Products { get; set; } = new();
    }

    public class OrderReviewProductDto
    {
        public long ProductId { get; set; }
        public string Name { get; set; }
    }
}
