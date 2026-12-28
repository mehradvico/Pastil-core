using Entities.Entities.CommonField;
using Entities.Entities.LocationField;
using Entities.Entities.PansionField;
using Entities.Entities.PetResanServiceField;
using Entities.Entities.SchoolField;
using Entities.Entities.GroomerField;
using Entities.Entities.Security;
using NetTopologySuite.Geometries;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Entities.Entities
{
    public class Trip : Id_Field
    {
        public string ReserveCode { get; private set; }
        public Point Origin { get; set; }
        public Point Destination { get; set; }
        public Point SecondDestination { get; set; }
        public long RouteLength { get; set; }
        public long? FromCityId { get; set; }
        public bool RoundTrip { get; set; }
        public string FromAddress { get; set; }
        public string ToAddress { get; set; }
        public long? DriverId { get; set; }
        public double Price { get; set; }
        public string UserDetail { get; set; }
        [MaxLength(1200)]
        public string DriverNote { get; set; }
        public string UserComment { get; set; }
        [MaxLength(512)]
        public string UserFeedbackTagsJson { get; set; }
        public int UserRate { get; set; }
        public DateTime? ReviewPromptShownAtUtc { get; set; }
        public string ConnectionId { get; set; }
        public string UserToken { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? TripStartDateTime { get; set; }
        public bool IsOnline { get; set; }
        public long DriverStatusId { get; set; }
        [ConcurrencyCheck]
        public long TripStatusId { get; set; }
        public bool IsPaid { get; set; }
        [ConcurrencyCheck]
        public int CheckoutRevision { get; set; }
        public DateTime? ManualPayDate { get; set; }
        public long? UserPetId { get; set; }
        public long UserId { get; set; }
        public long? TripStopId { get; set; }
        public int? StopMinutes { get; set; }
        public double DriverShare { get; set; }
        public double SiteShare { get; set; }
        public long? RebateId { get; set; }
        public double RebatePrice { get; set; }
        public double Discount { get; set; }
        public double PaymentPrice { get; set; }
        public bool FromWallet { get; set; }
        public double WalletPrice { get; set; }

        [NotMapped]
        public bool PlatformFunded => (ClinicReserveId.HasValue || CoachReserveId.HasValue || GroomerReserveId.HasValue) &&
            Price > 0 && PaymentPrice == 0 && Discount == Price;

        public int ProgressStageId { get; set; }
        public bool IsReturnLeg { get; set; }
        [ConcurrencyCheck]
        public DateTime? ProgressUpdateDate { get; set; }
        public int? VenueEstimatedWaitingMinutes { get; set; }
        public DateTimeOffset? VenueWaitingStartedAt { get; set; }
        public DateTimeOffset? VenuePlannedPickupAt { get; set; }
        public DateTimeOffset? VenueWaitingEndedAt { get; set; }
        public double? VenueWaitingUnitPrice { get; set; }
        public double? VenueWaitingPrice { get; set; }

        public long? ClinicReserveId { get; set; }
        public long? PansionReserveId { get; set; }
        public long? SchoolReserveId { get; set; }
        public long? GroomerReserveId { get; set; }
        public long? CoachReserveId { get; set; }
        public bool PaidWithReserve { get; set; }
        public long? PetResanServiceScheduleId { get; set; }
        public int? ScheduledLeadMinutes { get; set; }
        public DateTime? ScheduledDepartureAt { get; set; }
        public bool OwnerRidesAlong { get; set; }
        public bool ScheduledDispatched { get; set; }
        public DateTime? DriverReminderSentDate { get; set; }

        public int? CancelInitiatorId { get; set; }
        public long? CancelReasonCodeId { get; set; }
        public string CancelReasonDetail { get; set; }

        public long? VehicleTypeId { get; set; }

        public long? PreviousTripId { get; set; }

        public Code DriverStatus { get; set; }
        public Code TripStatus { get; set; }
        public Code CancelReasonCode { get; set; }
        public Code VehicleType { get; set; }
        public Trip PreviousTrip { get; set; }
        public UserPet UserPet { get; set; }
        public Driver Driver { get; set; }
        public City FromCity { get; set; }
        public TripStop TripStop { get; set; }
        public Rebate Rebate { get; set; }
        public Wallet Wallet { get; set; }
        public User User { get; set; }
        public Entities.ClinicField.ClinicReserve ClinicReserve { get; set; }
        public PansionReserve PansionReserve { get; set; }
        public SchoolReserve SchoolReserve { get; set; }
        public GroomerReserve GroomerReserve { get; set; }
        public Entities.CoachField.CoachReserve CoachReserve { get; set; }
        public PetResanServiceSchedule PetResanServiceSchedule { get; set; }
        public ICollection<TripOption> TripOptions { get; set; }
        public ICollection<TripPet> TripPets { get; set; }
    }
}
