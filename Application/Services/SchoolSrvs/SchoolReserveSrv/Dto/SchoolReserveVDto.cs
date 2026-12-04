using Application.Common.Dto.Field;
using Application.Services.Accounting.UserPetSrv.Dto;
using Application.Services.Dto;
using Application.Services.SchoolSrvs.SchoolCourseSrv.Dto;
using System;

namespace Application.Services.SchoolSrvs.SchoolReserveSrv.Dto
{
    public class SchoolReserveVDto : Id_FieldDto
    {
        public bool? CanComplete { get; set; }
        // سفر پت‌رسانِ متصل (اگر بود) و مبلغ کل قابل‌مشاهده (رزرو + پت‌رسان)؛ پرداختشان کاملاً جداست
        public Application.Services.TripSrv.TripSrv.Dto.LinkedPetResanTripVDto PetResanTrip { get; set; }
        public double TotalPrice { get; set; }
        public string ReserveCode { get; set; }
        public long SchoolCourseId { get; set; }
        public long BookerId { get; set; }
        public long UserPetId { get; set; }
        public double? FinalAmount { get; set; }
        public double ReceivedAtVenue { get; set; }
        public bool NotReceived { get; set; }
        public double DebtAmount { get; set; }
        public DateTime? DebtPaidDate { get; set; }
        public DateTime? DoneDate { get; set; }
        public string CompleteDetail { get; set; }
        public DateTime? ScheduledAt { get; set; }
        public double Price { get; set; }
        public bool FromWallet { get; set; }
        public double WalletPrice { get; set; }
        public double PaymentPrice { get; set; }
        public bool IsReserved { get; set; }
        public bool IsCancel { get; set; }
        public string CancelDetail { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? CancelDate { get; set; }
        public long? RebateId { get; set; }
        public double RebatePrice { get; set; }
        public int StatusId { get; set; }
        public int OwnerDecision { get; set; }
        public DateTime? OwnerDecisionDate { get; set; }

        public SchoolCourseVDto SchoolCourse { get; set; }
        public UserPetVDto UserPet { get; set; }
        public UserMinVDto Booker { get; set; }
    }
}
