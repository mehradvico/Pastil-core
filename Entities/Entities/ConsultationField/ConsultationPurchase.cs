using Entities.Entities.CommonField;
using Entities.Entities.Security;
using System;

namespace Entities.Entities
{
    public class ConsultationPurchase : Id_Field
    {
        public string PurchaseCode { get; set; }
        public long UserId { get; set; }
        public long ConsultationPackageId { get; set; }
        public long? ProviderId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }

        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public string PackageName { get; set; }
        public double Price { get; set; }

        public int Status { get; set; }

        public bool IsChatReservation { get; set; }
        public int ChatReservationRevision { get; set; }

        public bool FromWallet { get; set; }
        public double WalletPrice { get; set; }
        public double PaymentPrice { get; set; }
        public long? RebateId { get; set; }
        public double RebatePrice { get; set; }
        public double Discount { get; set; }
        public long? PaymentId { get; set; }
        public DateTime? PaidDate { get; set; }

        public decimal CommissionPercent { get; set; }
        public double ProviderShare { get; set; }
        public double SiteShare { get; set; }
        public bool Permitted { get; set; }

        public DateTime? ScheduledStart { get; set; }
        public DateTime? ScheduledEnd { get; set; }

        public DateTime? StartDeadline { get; set; }
        public long? AgentUserId { get; set; }
        public long? OnlineSessionId { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? ExpireDate { get; set; }

        public DateTime? CancelDate { get; set; }
        public string CancelReason { get; set; }
        public DateTime? RefundDate { get; set; }

        public int? Rate { get; set; }
        public string ReviewText { get; set; }
        public DateTime? ReviewedAt { get; set; }

        public DateTime CreateDate { get; set; }

        public User User { get; set; }
        public User AgentUser { get; set; }
        public ProviderField.Provider Provider { get; set; }
        public ClinicField.Clinic Clinic { get; set; }
        public CoachField.Coach Coach { get; set; }
        public ConsultationPackage ConsultationPackage { get; set; }
        public OnlineSession OnlineSession { get; set; }
        public Rebate Rebate { get; set; }
        public System.Collections.Generic.ICollection<ConsultationPurchasePet> Pets { get; set; }
    }
}
