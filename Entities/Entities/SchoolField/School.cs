using Entities.Entities.CommonField;
using Entities.Entities.ServiceCatalogField;
using Entities.Entities.LocationField;
using NetTopologySuite.Geometries;
using System.Collections.Generic;

namespace Entities.Entities.SchoolField
{
    public class School : Name_Field
    {
        public System.DateTime UpdateDate { get; set; }

        public long? ProviderId { get; set; }
        public bool Active { get; set; }
        public bool ShowToSite { get; set; }
        public bool Approve { get; set; }
        public string ApprovalValue { get; set; }
        public long StateId { get; set; }
        public long CityId { get; set; }
        public string Discription { get; set; }
        public string AddressValue { get; set; }
        public Point Location { get; set; }
        public int CommentCount { get; set; }
        public double RateAvg { get; set; }
        public int RateCount { get; set; }
        public long? PictureId { get; set; }
        public bool Suggested { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(5,2)")]
        public decimal CommissionPercent { get; set; }
        public bool Deleted { get; set; }
        public System.DateTime? DeleteDate { get; set; }
        public long? DeletedByUserId { get; set; }
        public string Regulations { get; set; }

        public ProviderField.Provider Provider { get; set; }
        public State State { get; set; }
        public City City { get; set; }
        public Picture Picture { get; set; }
        public ICollection<SchoolCourse> SchoolCourses { get; set; }
        public ICollection<SchoolComment> SchoolComments { get; set; }
        public ICollection<SchoolPicture> SchoolPictures { get; set; }
    }
}
