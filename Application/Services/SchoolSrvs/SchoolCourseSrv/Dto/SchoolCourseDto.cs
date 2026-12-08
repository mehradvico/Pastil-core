using Application.Common.Dto.Field;

namespace Application.Services.SchoolSrvs.SchoolCourseSrv.Dto
{
    public class SchoolCourseDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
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
        public int LateEnrollmentMode { get; set; }
        public int? FullRefundHoursBeforeStart { get; set; }
        public int? LateCancelRefundPercent { get; set; }
        public bool CertificateEnabled { get; set; }
        public bool Active { get; set; }
    }

    public class SchoolCourseCommissionDto
    {
        public long Id { get; set; }
        public decimal CommissionPercent { get; set; }
    }
}
