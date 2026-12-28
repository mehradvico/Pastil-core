using Application.Common.Dto.Field;
using Application.Common.Security;
using Application.Services.Filing.PictureSrv.Dto;
using DocumentFormat.OpenXml.Drawing;
using System;
using System.ComponentModel.DataAnnotations;
using System.Runtime.Serialization;

namespace Application.Services.Dto
{
    public class UserDto : Id_FieldDto
    {
        [Display(Name = nameof(Resource.Field.Mobile), ResourceType = typeof(Resource.Field))]
        [Required(ErrorMessageResourceType = typeof(Resource.Pattern),
        ErrorMessageResourceName = nameof(Resource.Pattern.PleaseInsertT1))]
        public string Mobile { get; set; }
        [Display(Name = nameof(Resource.Field.Email), ResourceType = typeof(Resource.Field))]

        public string Email { get; set; }
        [Display(Name = nameof(Resource.Field.FirstName), ResourceType = typeof(Resource.Field))]
        [Required(ErrorMessageResourceType = typeof(Resource.Pattern),
          ErrorMessageResourceName = nameof(Resource.Pattern.PleaseInsertT1))]
        [RegularExpression(@"^[؀-ۿ‌\s]{2,50}$",
          ErrorMessageResourceType = typeof(Resource.Pattern),
          ErrorMessageResourceName = nameof(Resource.Pattern.T1MustContainOnlyLetters))]
        public string FirstName { get; set; }
        [Display(Name = nameof(Resource.Field.LastName), ResourceType = typeof(Resource.Field))]
        [Required(ErrorMessageResourceType = typeof(Resource.Pattern),
       ErrorMessageResourceName = nameof(Resource.Pattern.PleaseInsertT1))]
        [RegularExpression(@"^[؀-ۿ‌\s]{2,50}$",
          ErrorMessageResourceType = typeof(Resource.Pattern),
          ErrorMessageResourceName = nameof(Resource.Pattern.T1MustContainOnlyLetters))]

        public string LastName { get; set; }
        [Display(Name = nameof(Resource.Field.ReferralCode), ResourceType = typeof(Resource.Field))]
        public string ReferralCode { get; set; }
        public Entities.Entities.Security.RegistrationReferralSource RegistrationReferralSource { get; set; }
        public string UsedReferralCode { get; set; }
        public long? ReferredByUserId { get; set; }
        public long? ReferredByClinicId { get; set; }
        public long? ReferredByStoreId { get; set; }

        [Display(Name = nameof(Resource.Field.Password), ResourceType = typeof(Resource.Field))]
        public string Password { get; set; }
        [Display(Name = nameof(Resource.Field.TwoFactorEnabled), ResourceType = typeof(Resource.Field))]
        [Required(ErrorMessageResourceType = typeof(Resource.Pattern),
        ErrorMessageResourceName = nameof(Resource.Pattern.PleaseInsertT1))]
        public bool TwoFactorEnabled { get; set; }
        [Display(Name = nameof(Resource.Field.Password), ResourceType = typeof(Resource.Field))]
        [Required(ErrorMessageResourceType = typeof(Resource.Pattern),
        ErrorMessageResourceName = nameof(Resource.Pattern.PleaseInsertT1))]
        public bool Locked { get; set; }
        public long? ProviderId { get; set; }
        public long? DriverId { get; set; }
        public string Expertise { get; set; }
        public bool IsProvider { get; set; }

        [IgnoreDataMember]
        public DateTime CreateDate { get; set; }
        public long RoleId { get; set; }
        public bool IsPrimaryAdmin => SuperAdminIdentity.IsPrimaryRole(RoleId);
        public string ClickGuid { get; set; }
        public bool IsFemale { get; set; }
        private DateTime? _birthDate;
        internal bool BirthDateSpecified { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? BirthDate
        {
            get => _birthDate;
            set { _birthDate = value; BirthDateSpecified = true; }
        }
        public long? PictureId { get; set; }

        public PictureVDto Picture { get; set; }

    }
}
