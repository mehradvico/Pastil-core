using Application.Common.Dto.Field;
using Application.Services.Accounting.PetBreedSrv.Dto;
using Application.Services.Accounting.PetSrv.Dto;
using Application.Services.SchoolSrvs.SchoolSrv.Dto;
using System.Collections.Generic;

namespace Application.Services.SchoolSrvs.SchoolCourseSrv.Dto
{
    public class SchoolCourseVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long SchoolId { get; set; }
        public string Discription { get; set; }
        public int CourseTypeId { get; set; }
        public double Price { get; set; }
        public int SessionCount { get; set; }
        public int SessionDurationMinutes { get; set; }
        // null = ظرفیت نامحدود
        public int? Capacity { get; set; }
        public long? PetId { get; set; }
        public long? PetBreedId { get; set; }
        public decimal CommissionPercent { get; set; }
        public int Level { get; set; }
        public long? PrerequisiteCourseId { get; set; }
        public string PrerequisiteCourseName { get; set; }
        public int LateEnrollmentMode { get; set; }
        public int FullRefundHoursBeforeStart { get; set; }
        public int LateCancelRefundPercent { get; set; }
        public bool CertificateEnabled { get; set; }
        public double RateAvg { get; set; }
        public int RateCount { get; set; }
        // قیمت ثبت‌نام همین الان (با ثبت‌نام دیرهنگامِ نسبی ممکن است از Price کمتر باشد)
        public double EnrollPrice { get; set; }
        public int RemainingSessions { get; set; }
        public bool Active { get; set; }

        public PetVDto Pet { get; set; }
        public PetBreedVDto PetBreed { get; set; }
        public SchoolVDto School { get; set; }
        public List<SchoolCourseSessionDto> SchoolCourseSessions { get; set; }
        public List<SchoolCourseVideoDto> SchoolCourseVideos { get; set; }

        public void HideMeetingLinks()
        {
            if (SchoolCourseSessions == null) return;
            foreach (var session in SchoolCourseSessions) session.MeetingUrl = null;
        }

        // ظرفیت باقی‌مانده - در سرویس محاسبه می‌شود (Capacity منهای تعداد ثبت‌نام‌های غیرلغوشده).
        // null یعنی دوره ظرفیت نامحدود دارد.
        public int? RemainingCapacity { get; set; }

        // پت‌های مورد پذیرش این دوره (چندبه‌چند - جایگزین/مکمل PetId/PetBreedId تکی بالا)
        public List<Application.Services.SchoolSrvs.SchoolCoursePetSrv.Dto.SchoolCoursePetVDto> AcceptedPets { get; set; }

        // خلاصه‌ی دوره - همگی در سرویس از روی SchoolCourseSessions محاسبه می‌شوند، ذخیره نمی‌شوند
        public bool IsSingleSession { get; set; }
        public System.DateTime? FirstSessionDate { get; set; }
        public System.DateTime? LastSessionDate { get; set; }
        // تعداد جلسات در هفته، از روی بازه‌ی واقعی جلسات (نه یک عدد فرضی)
        public double SessionsPerWeek { get; set; }
        // طول کل دوره به هفته‌ی تقویمی، از اولین تا آخرین جلسه
        public double TotalDurationWeeks { get; set; }
        // فعال + جلسه‌ی اول هنوز شروع نشده + ظرفیت دارد؛ ثبت‌نام و پرداخت هم سمت سرور با همین قاعده رد می‌شوند
        public bool IsRegistrationOpen { get; set; }
    }
}
