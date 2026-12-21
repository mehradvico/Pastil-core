using Application.Common.Dto.Input;
using Application.Services.Filing.PictureSrv.Dto;
using System;
using System.Collections.Generic;

namespace Application.Services.ConsultationSrvs.ConsultationAdminSrv.Dto
{
    public class ConsultationPurchaseAdminInputDto : BaseInputDto
    {
        public long? ProviderId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        public long? UserId { get; set; }
        public int? Status { get; set; }
        public int? ChannelId { get; set; }
        public bool? NeedsAdminAction { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public string ReservationKind { get; set; }
        public int? ReserveStatus { get; set; }
        public int? OwnerDecision { get; set; }
        public bool? OnlyPaid { get; set; }
        public bool? IsCancel { get; set; }
    }

    public class ConsultationPurchaseAdminVDto
    {
        public long Id { get; set; }
        public string PurchaseCode { get; set; }
        public long? ProviderId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        public string ReservationKind { get; set; }
        public string ProviderName { get; set; }
        public long UserId { get; set; }
        public string UserFullName { get; set; }
        public string UserMobile { get; set; }
        public long PackageId { get; set; }
        public string PackageName { get; set; }
        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public double Price { get; set; }
        public double RebatePrice { get; set; }
        public double WalletPrice { get; set; }
        public double PaymentPrice { get; set; }
        public decimal CommissionPercent { get; set; }
        public double ProviderShare { get; set; }
        public double SiteShare { get; set; }
        public double NetPaid { get; set; }
        public double RefundedAmount { get; set; }
        public bool Permitted { get; set; }
        public int Status { get; set; }
        public bool IsChatReservation { get; set; }
        public int ChatReservationRevision { get; set; }
        public bool NeedsAdminAction { get; set; }
        public DateTime ServerNow { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? PaidDate { get; set; }
        public DateTime? StartDeadline { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? ExpireDate { get; set; }
        public int CallSeconds { get; set; }
        public DateTime? CallStartDate { get; set; }
        public DateTime? CallEndDate { get; set; }
        public int MessageCount { get; set; }
        public DateTime? CancelDate { get; set; }
        public string CancelReason { get; set; }
        public DateTime? RefundDate { get; set; }
        public long? AgentUserId { get; set; }
        public string AgentFullName { get; set; }
        public long? OnlineSessionId { get; set; }
        public long? PaymentId { get; set; }
    }

    public class ConsultationPurchaseAdminSearchDto
    {
        public int PageIndex { get; set; }
        public int PageSize { get; set; }
        public int TotalCount { get; set; }
        public List<ConsultationPurchaseAdminVDto> List { get; set; } = new();
    }

    public class ConsultationPurchaseAdminSummaryDto
    {
        public int TotalCount { get; set; }
        public Dictionary<int, int> CountByStatus { get; set; } = new();
        public double GrossPrice { get; set; }
        public double RebateTotal { get; set; }
        public double NetPaidTotal { get; set; }
        public double RefundedTotal { get; set; }
        public double ProviderShareCompleted { get; set; }
        public double SiteShareCompleted { get; set; }
        public double SettledShare { get; set; }
        public double UnsettledShare { get; set; }
        public int PurchasedMinutes { get; set; }
        public long TalkSeconds { get; set; }
    }

    public class ConsultationPackageAdminVDto
    {
        public long Id { get; set; }
        public long ProviderId { get; set; }
        public string ProviderName { get; set; }
        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public double Price { get; set; }
        public bool Active { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public long? PictureId { get; set; }
        public PictureVDto Picture { get; set; }
        public int SortOrder { get; set; }
    }

    public class ConsultationVenueAdminVDto
    {
        public string Kind { get; set; }
        public long VenueId { get; set; }
        public string VenueName { get; set; }
        public int ActivePackages { get; set; }
        public int PendingPackages { get; set; }
        public double MinPrice { get; set; }
        public double MaxPrice { get; set; }
        public int PurchasesCount { get; set; }
    }

    public class ConsultationVenuePackageAdminVDto
    {
        public long Id { get; set; }
        public string Kind { get; set; }
        public long VenueId { get; set; }
        public string VenueName { get; set; }
        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public double Price { get; set; }
        public bool Active { get; set; }
        public bool Approved { get; set; }
        public bool Bookable { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public decimal CommissionPercent { get; set; }
        public int SortOrder { get; set; }
    }

    public class ConsultationClinicAdminVDto
    {
        public long ProviderId { get; set; }
        public string ProviderName { get; set; }
        public int ActivePackages { get; set; }
        public double MinPrice { get; set; }
        public double MaxPrice { get; set; }
        public int PurchasesCount { get; set; }
    }

    public class ConsultationAdminMessageVDto
    {
        public long Id { get; set; }
        public long SenderUserId { get; set; }
        public string SenderName { get; set; }
        public bool IsCustomer { get; set; }
        public string Content { get; set; }
        public string ImageUrl { get; set; }
        public string ImageThumbnailUrl { get; set; }
        public bool Deleted { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? DeliveredDate { get; set; }
        public DateTime? ReadDate { get; set; }
    }
}
