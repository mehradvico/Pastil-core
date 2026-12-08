using Application.Common.Dto.Field;
using Application.Common.Dto.LocationPoint;
using System.ComponentModel.DataAnnotations;
using System.Runtime.Serialization;

namespace Application.Services.Order.AddressSrv.Dto
{
    public class AddressDto : Name_FieldDto
    {
        private string _buildingNumber;

        [Display(Name = nameof(Resource.Field.City), ResourceType = typeof(Resource.Field))]
        [Required(ErrorMessageResourceType = typeof(Resource.Pattern),
ErrorMessageResourceName = nameof(Resource.Pattern.PleaseSelectT1))]
        public long CityId { get; set; }
        [Display(Name = nameof(Resource.Field.Name), ResourceType = typeof(Resource.Field))]
        [Required(ErrorMessageResourceType = typeof(Resource.Pattern),
ErrorMessageResourceName = nameof(Resource.Pattern.PleaseInsertT1))]
        public string FirstName { get; set; }
        [Display(Name = nameof(Resource.Field.LastName), ResourceType = typeof(Resource.Field))]
        [Required(ErrorMessageResourceType = typeof(Resource.Pattern),
ErrorMessageResourceName = nameof(Resource.Pattern.PleaseInsertT1))]
        public string LastName { get; set; }
        public string Phone { get; set; }
        [Display(Name = nameof(Resource.Field.Mobile), ResourceType = typeof(Resource.Field))]
        [Required(ErrorMessageResourceType = typeof(Resource.Pattern),
ErrorMessageResourceName = nameof(Resource.Pattern.PleaseInsertT1))]
        public string Mobile { get; set; }
        [Display(Name = nameof(Resource.Field.AddressValue), ResourceType = typeof(Resource.Field))]
        [Required(ErrorMessageResourceType = typeof(Resource.Pattern),
ErrorMessageResourceName = nameof(Resource.Pattern.PleaseInsertT1))]
        public string AddressValue { get; set; }
        [Display(Name = nameof(Resource.Field.BuildingNumber), ResourceType = typeof(Resource.Field))]
        [MaxLength(20)]
        public string BuildingNumber
        {
            get => _buildingNumber;
            set
            {
                _buildingNumber = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
                HasBuildingNumber = true;
            }
        }
        // An older client can edit the address while omitting the building number.
        internal bool HasBuildingNumber { get; private set; }
        [MaxLength(20)]
        public string Unit { get; set; }
        [MaxLength(20)]
        public string Floor { get; set; }
        public PointDto Location { get; set; }
        public string PostalCode { get; set; }
        public string NationalCode { get; set; }
        public bool IsSelected { get; set; }
        [IgnoreDataMember]
        public long UserId { get; set; }

    }
}
