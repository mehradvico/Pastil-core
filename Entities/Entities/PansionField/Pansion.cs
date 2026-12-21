using Entities.Entities.CommonField;
using Entities.Entities.ServiceCatalogField;
using Entities.Entities.LocationField;
using NetTopologySuite.Geometries;
using System;
using System.Collections.Generic;
using System.ComponentModel.Design;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Entities.Entities.PansionField
{
    public class Pansion : Name_Field
    {
        public System.DateTime UpdateDate { get; set; }

        public bool? IsDaycare { get; set; } = false;
        // A migrated daycare shares hourly booking history with its original boarding profile.
        public long? SplitFromPansionId { get; set; }
        public long? ProviderId { get; set; }
        public bool Active {  get; set; }
        public bool ShowToSite { get; set; }
        public bool Approve { get; set; }
        public string ApprovalValue { get; set; }
        public long StateId { get; set; }
        public long CityId { get; set; } 
        public string Discription {  get; set; }
        public string AddressValue { get; set; }
        public Point Location { get; set; }
        public int CommentCount { get; set; }
        public double RateAvg { get; set; }
        public int RateCount { get; set; }
        public long? PictureId { get; set; }
        public bool Suggested { get; set; }
        public bool Deleted { get; set; }
        public System.DateTime? DeleteDate { get; set; }
        public long? DeletedByUserId { get; set; }
        public bool OffersNormalBoarding { get; set; } = true;
        public bool IsInfectious { get; set; }
        public bool IsNonInfectiousCare { get; set; }
        public bool DaycareInfectiousOnly { get; set; }
        public double PansionPrice { get; set; }
        public double InfectiousPrice { get; set; }
        public double TherapeuticPrice { get; set; }
        public double SchoolPrice { get; set; }
        public string Regulations { get; set; }
        public string OpenHour { get; set; }
        public string CloseHour { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(5,2)")]
        public decimal CommissionPercent { get; set; }
        public decimal DailyCommissionPercent { get; set; }
        public decimal HourlyCommissionPercent { get; set; }
        public ProviderField.Provider Provider { get; set; }
        public State State { get; set; }
        public City City { get; set; }  
        public Picture Picture { get; set; }
        public ICollection<PansionPet> PansionPets { get; set; }
        public ICollection<PansionComment> PansionComments { get; set; }
        public ICollection<PansionPicture> PansionPictures { get; set; }
    }
}
