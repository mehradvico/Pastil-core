using Entities.Entities.CommonField;
using System;
using System.Collections.Generic;

namespace Entities.Entities
{
    public enum MissingProductStatus
    {
        Draft = 0,
        Submitted = 1,
        Approved = 2,
        Rejected = 3
    }

    public class MissingProduct : Id_Field
    {
        public long StoreId { get; set; }
        public string Name { get; set; }

        public string NormalizedName { get; set; }
        public string Brand { get; set; }
        public string PackageSize { get; set; }
        public string Description { get; set; }
        public string Barcode { get; set; }
        public long? Price { get; set; }
        public int? Quantity { get; set; }
        public long? PictureId { get; set; }
        public MissingProductStatus Status { get; set; }
        public string RejectionReason { get; set; }
        public string Source { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime UpdateDate { get; set; }
        public DateTime? SubmittedDate { get; set; }
        public DateTime? ReviewedDate { get; set; }
        public long? ReviewedByUserId { get; set; }

        public long? ProductId { get; set; }
        public long? ProductItemId { get; set; }

        public Store Store { get; set; }

        public Picture Picture { get; set; }
        public ICollection<MissingProductPicture> Pictures { get; set; } = new List<MissingProductPicture>();
        public Product Product { get; set; }
    }
}
