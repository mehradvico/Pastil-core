using Entities.Entities.CommonField;
using System;

namespace Entities.Entities
{
    /// <summary>Private invoice file and explicitly confirmed financial metadata. Monetary fields are toman.</summary>
    public class ReserveInvoice : Id_Field
    {
        public string Kind { get; set; }
        public long ReserveId { get; set; }
        public bool IsAdditional { get; set; }
        public long? ParentInvoiceId { get; set; }
        public string InvoiceNumber { get; set; }
        public string FileName { get; set; }
        public string ContentType { get; set; }
        public byte[] Content { get; set; }
        public long UploadedByUserId { get; set; }
        public DateTime CreatedAt { get; set; }
        /// <summary>Printed/source currency: IRR or IRT. Stored monetary fields are always normalized to IRT.</summary>
        public string InvoiceCurrency { get; set; }
        public decimal? Subtotal { get; set; }
        public decimal? TaxAmount { get; set; }
        public decimal? TaxPercent { get; set; }
        public decimal? DiscountAmount { get; set; }
        /// <summary>Printed grand total, independent of the sum of catalog package prices.</summary>
        public decimal? FinalAmount { get; set; }
        /// <summary>JSON array of confirmed invoice rows, with all money normalized to toman.</summary>
        public string LineItemsJson { get; set; }
        public DateTime? FinancialsConfirmedAt { get; set; }
        public long? FinancialsConfirmedByUserId { get; set; }
    }
}
