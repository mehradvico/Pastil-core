using System;
using System.Collections.Generic;

namespace Application.Services.ProductSrvs.ProductImageSuggestionSrv.Dto
{

    public class ProductImageSuggestionDto
    {
        public long Id { get; set; }
        public long ProductId { get; set; }
        public string ProductName { get; set; }

        public string PictureUrl { get; set; }

        public string Status { get; set; }

        public string RejectionReason { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateTime? ReviewedAtUtc { get; set; }
    }

    public class ProductImageSuggestionListDto
    {
        public List<ProductImageSuggestionDto> Items { get; set; } = new();
        public int Total { get; set; }
    }


    public class ProductImageSuggestionAdminDto : ProductImageSuggestionDto
    {
        public long StoreId { get; set; }
        public string StoreName { get; set; }
        public string BrandName { get; set; }

        public string ProductPictureUrl { get; set; }
        public bool ProductHasPicture { get; set; }

        public string ReplacedPictureUrl { get; set; }
    }

    public class ProductImageSuggestionAdminListDto
    {
        public List<ProductImageSuggestionAdminDto> Items { get; set; } = new();
        public int Total { get; set; }
    }

    public class ProductImageSuggestionAdminSearchDto
    {
        public string Status { get; set; }
        public string Q { get; set; }
        public long? StoreId { get; set; }
        public long? ProductId { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class ProductImageSuggestionApproveDto
    {
        public long Id { get; set; }

        public bool ConfirmReplace { get; set; }
    }

    public class ProductImageSuggestionApproveResultDto
    {
        public long ProductId { get; set; }

        public bool Replaced { get; set; }
    }

    public class ProductImageSuggestionRejectDto
    {
        public long Id { get; set; }
        public string Reason { get; set; }
    }
}
