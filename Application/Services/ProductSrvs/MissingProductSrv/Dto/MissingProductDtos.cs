using System;
using System.Collections.Generic;

namespace Application.Services.ProductSrvs.MissingProductSrv.Dto
{

    public class MissingProductBatchItemDto
    {
        public string Name { get; set; }
        public string Brand { get; set; }
        public string PackageSize { get; set; }
        public string Source { get; set; }
        /// <summary>Client-requested state. The server determines the initial state from Source.</summary>
        public string Status { get; set; }
        public string Barcode { get; set; }
        public long? Price { get; set; }
        public int? Quantity { get; set; }
    }

    public class MissingProductBatchInputDto
    {
        public List<MissingProductBatchItemDto> Items { get; set; } = new();
    }

    public class MissingProductBatchResultDto
    {
        public int Created { get; set; }
        public int AlreadyKnown { get; set; }
    }

    public class MissingProductUpdateDto
    {
        public long Id { get; set; }
        public string Name { get; set; }
        public string Brand { get; set; }
        public string PackageSize { get; set; }
        public string Description { get; set; }
        /// <summary>Omit to keep the stored barcode. Send an empty string to clear it.</summary>
        public string Barcode { get; set; }
        public long? Price { get; set; }
        public int? Quantity { get; set; }
    }

    public class MissingProductPictureDto
    {
        public long PictureId { get; set; }
        public string PictureUrl { get; set; }
    }

    public class MissingProductDto
    {
        public long Id { get; set; }
        public string Name { get; set; }
        public string Brand { get; set; }
        public string PackageSize { get; set; }
        public string Description { get; set; }
        public string Barcode { get; set; }
        public long? Price { get; set; }
        public int? Quantity { get; set; }

        public string PictureUrl { get; set; }

        public List<MissingProductPictureDto> Pictures { get; set; } = new();

        public string Status { get; set; }
        public string RejectionReason { get; set; }
        public string Source { get; set; }
        public DateTime CreatedAtUtc { get; set; }

        public long? ProductId { get; set; }
    }

    public class MissingProductListDto
    {
        public List<MissingProductDto> Items { get; set; } = new();
        public int Total { get; set; }
    }


    public class MissingProductSimilarProductDto
    {
        public long ProductId { get; set; }
        public string Name { get; set; }
        public string BrandName { get; set; }
        public string PictureUrl { get; set; }
    }

    public class MissingProductAdminDto : MissingProductDto
    {
        public long StoreId { get; set; }
        public string StoreName { get; set; }
        public long? ProductItemId { get; set; }
        public DateTime? SubmittedAtUtc { get; set; }
        public DateTime? ReviewedAtUtc { get; set; }

        public List<MissingProductSimilarProductDto> SimilarProducts { get; set; }
    }

    public class MissingProductAdminListDto
    {
        public List<MissingProductAdminDto> Items { get; set; } = new();
        public int Total { get; set; }
        public bool HasMore { get; set; }
    }

    public class MissingProductAdminSearchDto
    {
        public string Status { get; set; }
        public long? StoreId { get; set; }
        public string Q { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public bool Continuous { get; set; }
        public long? AfterId { get; set; }
        public DateTime? AfterSubmittedAtUtc { get; set; }
    }

    public class MissingProductApproveDto
    {
        public long Id { get; set; }

        public string Name { get; set; }

        public string ProductLabel { get; set; }
        public long CategoryId { get; set; }
        public long? BrandId { get; set; }
        public string SecondName { get; set; }
        public string Summary { get; set; }
        public string Description { get; set; }
        /// <summary>Optional catalog barcode override. Omit it to use the reported barcode or send an empty string to clear it.</summary>
        public string Barcode { get; set; }

        public long? PictureId { get; set; }
        public long? Price { get; set; }
        public int? Quantity { get; set; }
    }

    public class MissingProductApproveResultDto
    {
        public long ProductId { get; set; }

        public bool StoreItemCreated { get; set; }
        public long? ProductItemId { get; set; }
    }

    public class MissingProductLinkDto
    {
        public long Id { get; set; }
        public long ProductId { get; set; }

        public long? Price { get; set; }
        public int? Quantity { get; set; }
    }

    public class MissingProductRejectDto
    {
        public long Id { get; set; }
        public string Reason { get; set; }
    }

    public class MissingProductBulkApproveDto
    {
        public List<MissingProductBulkApprovalItemDto> Items { get; set; } = new();
    }

    public class MissingProductBulkApprovalItemDto
    {
        public long Id { get; set; }
        public long CategoryId { get; set; }
    }

    public class MissingProductBulkRejectDto
    {
        public List<long> Ids { get; set; } = new();
        public string Reason { get; set; }
    }

    public class MissingProductBulkReviewItemDto
    {
        public long Id { get; set; }
        public bool Succeeded { get; set; }
        public bool StillPending { get; set; }
        public string Message { get; set; }
    }
}
