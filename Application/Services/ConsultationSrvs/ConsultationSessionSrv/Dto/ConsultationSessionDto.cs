using Application.Services.Filing.PictureSrv.Dto;
using System;
using System.Collections.Generic;

namespace Application.Services.ConsultationSrvs.ConsultationSessionSrv.Dto
{
    public class ConsultationSessionStartDto
    {
        public string FirstMessage { get; set; }
        public int? ChatReservationRevision { get; set; }
    }

    public class ConsultationAgentItemVDto
    {
        public bool CanViewMedicalRecords { get; set; }
        public long Id { get; set; }
        public string PurchaseCode { get; set; }
        public long? ProviderId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        public string ProviderName { get; set; }
        public string PackageName { get; set; }
        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public int Status { get; set; }
        public bool IsChatReservation { get; set; }
        public int ChatReservationRevision { get; set; }
        public bool NeedsAdminAction { get; set; }
        public bool RequiresProviderFirstMessage { get; set; }
        public DateTime? PaidDate { get; set; }
        public DateTime? StartDeadline { get; set; }
        public DateTime? ScheduledStart { get; set; }
        public DateTime? ScheduledEnd { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? ExpireDate { get; set; }
        public long? OnlineSessionId { get; set; }
        public long UserId { get; set; }
        public string UserFullName { get; set; }
        public string UserMobile { get; set; }
        public PictureVDto UserPicture { get; set; }
        public long? AgentUserId { get; set; }
        public bool CanStart { get; set; }
        public bool CanEnter { get; set; }
        public bool CanAssign { get; set; }
        public string AgentName { get; set; }
        public List<ConsultationAssignableAgentVDto> AssignableAgents { get; set; }
        public List<ConsultationCustomerPetVDto> CustomerPets { get; set; }
        public bool HasSelectedPets { get; set; }
        public DateTime ServerNow { get; set; }
    }

    public class ConsultationCustomerPetVDto
    {
        public long UserPetId { get; set; }
        public string Name { get; set; }
        public string PetName { get; set; }
        public PictureVDto Picture { get; set; }
    }

    public class ConsultationPetProfileVDto
    {
        public long UserPetId { get; set; }
        public string Name { get; set; }
        public string PetName { get; set; }
        public string BreedName { get; set; }
        public string Breed2Name { get; set; }
        public bool IsMixBreed { get; set; }
        public bool IsMale { get; set; }
        public bool IsSterile { get; set; }
        public DateTime Birthday { get; set; }
        public int AgeMonths { get; set; }
        public string Size { get; set; }
        public string Weight { get; set; }
        public string MicroChipCode { get; set; }
        public string SpecificDisease { get; set; }
        public string SpecificMedicine { get; set; }
        public PictureVDto Picture { get; set; }
        public List<ConsultationPetRecordVDto> Records { get; set; } = new();
        public List<ConsultationPetVisitVDto> ClinicVisits { get; set; } = new();
        public List<ConsultationPetVisitVDto> PastConsultations { get; set; } = new();
    }

    public class ConsultationPetRecordVDto
    {
        public long Id { get; set; }
        public string Text { get; set; }
        public string OperatorName { get; set; }
        public DateTime CreateDate { get; set; }
    }

    public class ConsultationPetVisitVDto
    {
        public long Id { get; set; }
        public DateTime Date { get; set; }
        public string VenueName { get; set; }
        public string Title { get; set; }
        public string Note { get; set; }
    }

    public class ConsultationAssignableAgentVDto
    {
        public long UserId { get; set; }
        public string FullName { get; set; }
    }

    public class ConsultationSessionInfoVDto
    {
        public bool CanViewMedicalRecords { get; set; }
        public long PurchaseId { get; set; }
        public long OnlineSessionId { get; set; }
        public int ChannelId { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime ExpireDate { get; set; }
        public DateTime ServerNow { get; set; }
        public long UserId { get; set; }
        public string UserFullName { get; set; }
        public string UserMobile { get; set; }
    }

    public class ConsultationActiveWindowVDto
    {
        public long PurchaseId { get; set; }
        public long OnlineSessionId { get; set; }
        public string PackageName { get; set; }
        public int ChannelId { get; set; }
        public int DurationMinutes { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime ExpireDate { get; set; }
        public DateTime ServerNow { get; set; }
        public string ProviderName { get; set; }
        public string AgentFullName { get; set; }
    }
}
