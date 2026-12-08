using Entities.Entities.CommonField;
using Entities.Entities.Security;
using System;

namespace Entities.Entities.SchoolField
{
    public class SchoolReserve : Id_Field, IVenueCompletableReserve
    {
        public string ReserveCode { get; set; }
        public long SchoolCourseId { get; set; }
        public long BookerId { get; set; }
        public long UserPetId { get; set; }

        public double Price { get; set; }
        public bool FromWallet { get; set; }
        public double WalletPrice { get; set; }
        public double PaymentPrice { get; set; }
        public bool IsReserved { get; set; }
        public bool IsCancel { get; set; }
        public string CancelDetail { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? CancelDate { get; set; }
        public double Discount { get; set; }
        public long? RebateId { get; set; }
        public double RebatePrice { get; set; }
        public int StatusId { get; set; }
        public int OwnerDecision { get; set; }
        public DateTime? OwnerDecisionDate { get; set; }

        public DateTime? ScheduledAt { get; set; }
        public double? FinalAmount { get; set; }
        public double ReceivedAtVenue { get; set; }
        public bool NotReceived { get; set; }
        public string CompleteDetail { get; set; }
        public long? CompletedByUserId { get; set; }
        public System.DateTime? DoneDate { get; set; }
        public double DebtAmount { get; set; }
        public System.DateTime? DebtPaidDate { get; set; }
        public bool DebtPaidByWallet { get; set; }
        public bool FinalCommissionApplied { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(18,2)")]
        public decimal CommissionPercent { get; set; }

        public double ProviderShare { get; set; }
        public double SiteShare { get; set; }
        public bool Permitted { get; set; }

        public SchoolCourse SchoolCourse { get; set; }
        public UserPet UserPet { get; set; }
        public Rebate Rebate { get; set; }
        public User Booker { get; set; }
    }
}
