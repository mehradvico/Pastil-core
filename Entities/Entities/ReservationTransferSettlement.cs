using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Entities.Entities;

public class ReservationTransferSettlement
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public long TransferId { get; set; }
    [Required, MaxLength(12)]
    public string Kind { get; set; }
    public long ReserveId { get; set; }
    public long BookerId { get; set; }
    public double OriginalPaid { get; set; }
    public double TotalPrice { get; set; }
    public double RequiredDeposit { get; set; }
    public double NetPaidAtTransfer { get; set; }
    public double ReceivedAmount { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public long? PaymentId { get; set; }
    public long? CashReceivedBy { get; set; }
    public long? CashVenueId { get; set; }
    public long? CashProviderId { get; set; }
    public long? CashSettlementId { get; set; }
}
