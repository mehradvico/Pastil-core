using Application.Common.Dto.Field;
using Application.Services.Filing.PictureSrv.Dto;
using Application.Services.LocationFields.UserCurrentLocationSrv.Dto;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Application.Services.Dto
{
    public sealed record UserPetTypeCountDto(string Name, int Count);

    public class UserVDto : Id_FieldDto
    {

        public string Mobile { get; set; }
        public string Email { get; set; }
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string FullName { get; set; }
        public bool Locked { get; set; }
        public string ReferralCode { get; set; }
        public Entities.Entities.Security.RegistrationReferralSource RegistrationReferralSource { get; set; }
        public string UsedReferralCode { get; set; }
        public long? ReferredByUserId { get; set; }
        public long? ReferredByClinicId { get; set; }
        public long? ReferredByStoreId { get; set; }
        public long? PictureId { get; set; }
        public long? ProviderId { get; set; }
        public long? DriverId { get; set; }
        public string Expertise { get; set; }
        public bool IsProvider { get; set; }
        public DateTime CreateDate { get; set; }

        public long RoleId { get; set; }
        public string RoleName { get; set; }
        public bool IsFemale { get; set; }

        public PictureVDto Picture { get; set; }
        public UserCurrentLocationVDto UserCurrentLocation { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<UserPetTypeCountDto> PetSummary { get; set; }
    }
}
