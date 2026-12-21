using Application.Common.Dto.Field;
using Application.Common.Dto.LocationPoint;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.PansionSrvs.PansionSrv.Dto
{
    public class PansionDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        /// <summary>نوع پروفایل هنگام ثبت الزامی است. مهد ساعتی با شناسه‌ای جدا از پانسیون ثبت می‌شود.</summary>
        public bool? IsDaycare { get; set; }
        public long? ProviderId { get; set; }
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
        /// <summary>پذیرش شبانهٔ پت سالم. فرم چندانتخابی هر سه گزینهٔ پذیرش را صریح می‌فرستد.</summary>
        public bool? OffersNormalBoarding { get; set; }
        public bool? IsInfectious { get; set; }
        /// <summary>پانسیون درمانی برای پت بیمار غیرعفونی.</summary>
        public bool? IsNonInfectiousCare { get; set; }
        public double PansionPrice { get; set; }
        public double SchoolPrice { get; set; }
        public string Regulations { get; set; }
        public string OpenHour { get; set; }
        public string CloseHour { get; set; }
    }
}
