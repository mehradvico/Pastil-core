using Application.Common.Enumerable;
using System;
using System.Collections.Generic;

namespace Application.Services.ConsultationSrvs.ConsultationPurchaseSrv.Dto
{
    public class ConsultationPurchaseCreateDto
    {
        public long PackageId { get; set; }
        public bool FromWallet { get; set; }
        public long? MerchantId { get; set; }
        public string RebateCode { get; set; }
        public DateTime? ScheduledStart { get; set; }
        public List<long> UserPetIds { get; set; }
    }

    public class ConsultationPurchasePetVDto
    {
        public long UserPetId { get; set; }
        public string Name { get; set; }
        public string PetName { get; set; }
        public string PictureUrl { get; set; }
    }

    public class ConsultationPurchaseVDto
    {
        public long Id { get; set; }
        public string PurchaseCode { get; set; }
        public long? ProviderId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        public string ProviderName { get; set; }
        public string PackageName { get; set; }
        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public double Price { get; set; }
        public double RebatePrice { get; set; }
        public double PaymentPrice { get; set; }
        public double WalletPrice { get; set; }
        public int Status { get; set; }
        public bool IsChatReservation { get; set; }
        public int ChatReservationRevision { get; set; }
        public bool NeedsAdminAction { get; set; }
        public bool RequiresProviderFirstMessage { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? PaidDate { get; set; }
        public DateTime? StartDeadline { get; set; }
        public DateTime? ScheduledStart { get; set; }
        public DateTime? ScheduledEnd { get; set; }
        public DateTime? CancelAllowedUntil { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? ExpireDate { get; set; }
        public long? OnlineSessionId { get; set; }
        public DateTime? CancelDate { get; set; }
        public DateTime? RefundDate { get; set; }
        public DateTime ServerNow { get; set; }
        public int? Rate { get; set; }
        public string ReviewText { get; set; }
        public DateTime? ReviewedAt { get; set; }
        public List<ConsultationPurchasePetVDto> Pets { get; set; } = new();
    }

    public class ConsultationPurchaseReviewDto
    {
        public int Rate { get; set; }
        public string Text { get; set; }
    }
}
