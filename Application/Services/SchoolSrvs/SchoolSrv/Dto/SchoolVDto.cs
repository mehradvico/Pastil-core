using Application.Common.Dto.Field;
using Application.Common.Dto.LocationPoint;
using Application.Services.Filing.PictureSrv.Dto;
using Application.Services.LocationFields.CitySrv.Dto;
using Application.Services.LocationFields.StateSrv.Dto;
using Application.Services.SchoolSrvs.SchoolCourseSrv.Dto;
using System.Collections.Generic;

namespace Application.Services.SchoolSrvs.SchoolSrv.Dto
{
    public class SchoolVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long? ProviderId { get; set; }
        // نام ارائه‌دهنده‌ی مالک (نام کاربرِ ارائه‌دهنده)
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
        public decimal CommissionPercent { get; set; }
        public double RateAvg { get; set; }
        public int RateCount { get; set; }
        public long? PictureId { get; set; }
        public bool Suggested { get; set; }
        // حذف نرم (فقط ادمین فهرست حذف‌شده‌ها را می‌بیند)
        public bool Deleted { get; set; }
        public System.DateTime? DeleteDate { get; set; }
        public string Regulations { get; set; }
        public StateVDto State { get; set; }
        public CityVDto City { get; set; }
        public PictureVDto Picture { get; set; }
        public List<SchoolCourseDto> SchoolCourses { get; set; }

        // گالری عکس مدرسه (مثل پانسیون)
        public List<Application.Services.SchoolSrvs.SchoolPictureSrv.Dto.SchoolPictureVDto> SchoolPictures { get; set; }
    }
}
