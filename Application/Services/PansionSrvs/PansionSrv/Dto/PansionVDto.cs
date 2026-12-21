using Application.Common.Dto.LocationPoint;
using Application.Common.Dto.Field;
using Application.Services.Filing.PictureSrv.Dto;
using Application.Services.LocationFields.CitySrv.Dto;
using Application.Services.LocationFields.StateSrv.Dto;
using Application.Services.PansionSrvs.PansionCommentSrv.Dto;
using Application.Services.PansionSrvs.PansionPetSrv.Dto;
using Application.Services.PansionSrvs.PansionPictureSrv.Dto;
using Entities.Entities;
using Entities.Entities.PansionField;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.PansionSrvs.PansionSrv.Dto
{
    public class PansionVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public bool? IsDaycare { get; set; }
        public bool OffersDaycare => IsDaycare != false;
        public bool DaycareInfectiousOnly { get; set; }
        public long? ProviderId { get; set; }
        public string ProviderName { get; set; }
        public Application.Services.ProviderSrvs.ProviderSrv.Dto.ProviderMinVDto Provider { get; set; }
        public List<Application.Services.PansionSrvs.PansionSrv.Dto.PublicVenueMemberDto> Members { get; set; } = new();
        public bool Active { get; set; }
        public bool ShowToSite { get; set; }
        public bool Approve { get; set; }
        public string ApprovalValue { get; set; }
        public long StateId { get; set; }
        public long CityId { get; set; }
        public string Discription { get; set; }
        public string AddressValue { get; set; }
        public PointDto Location { get; set; }
        public int CommentCount { get; set; }
        public double RateAvg { get; set; }
        public int RateCount { get; set; }
        public long? PictureId { get; set; }
        public bool Suggested { get; set; }
        public bool Deleted { get; set; }
        public System.DateTime? DeleteDate { get; set; }
        public bool OffersNormalBoarding { get; set; }
        public bool IsInfectious { get; set; }
        public bool IsNonInfectiousCare { get; set; }
        public double PansionPrice { get; set; }
        public double InfectiousPrice { get; set; }
        public double TherapeuticPrice { get; set; }
        public double SchoolPrice { get; set; }
        public string Regulations { get; set; }
        public string OpenHour { get; set; }
        public string CloseHour { get; set; }
        public decimal CommissionPercent { get; set; }
        public decimal DailyCommissionPercent { get; set; }
        public decimal HourlyCommissionPercent { get; set; }
        public StateVDto State { get; set; }
        public CityVDto City { get; set; }
        public PictureVDto Picture { get; set; }
        public List<PansionPetVDto> PansionPets { get; set; }
        public List<PansionCommentVDto> PansionComments { get; set; }
        public List<PansionPictureVDto> PansionPictures { get; set; }
    }
}
