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

        public int? RemainingCapacity { get; set; }

        public List<Application.Services.SchoolSrvs.SchoolCoursePetSrv.Dto.SchoolCoursePetVDto> AcceptedPets { get; set; }

        public bool IsSingleSession { get; set; }
        public System.DateTime? FirstSessionDate { get; set; }
        public System.DateTime? LastSessionDate { get; set; }
        public double SessionsPerWeek { get; set; }
        public double TotalDurationWeeks { get; set; }
        public bool IsRegistrationOpen { get; set; }
    }
}
