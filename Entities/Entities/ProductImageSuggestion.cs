using Entities.Entities.CommonField;
using System;

namespace Entities.Entities
{
    public enum ProductImageSuggestionStatus
    {
        Pending = 0,
        Approved = 1,
        Rejected = 2
    }

    public class ProductImageSuggestion : Id_Field
    {
        public long ProductId { get; set; }
        public long StoreId { get; set; }
        public long PictureId { get; set; }
        public ProductImageSuggestionStatus Status { get; set; }
        public string RejectionReason { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? ReviewedDate { get; set; }
        public long? ReviewedByUserId { get; set; }

        public long? ReplacedPictureId { get; set; }

        public Product Product { get; set; }
        public Store Store { get; set; }
        public Picture Picture { get; set; }
    }
}
