using Entities.Entities.CommonField;
using System.Collections.Generic;

namespace Entities.Entities.SchoolField
{
    public class SchoolCourse : Name_Field
    {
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
        public int FullRefundHoursBeforeStart { get; set; }
        public int LateCancelRefundPercent { get; set; }
        public bool CertificateEnabled { get; set; }
        public double RateAvg { get; set; }
        public int RateCount { get; set; }
        public bool Active { get; set; }
        public bool Deleted { get; set; }

        public School School { get; set; }
        public Pet Pet { get; set; }
        public PetBreed PetBreed { get; set; }
        public ICollection<SchoolCourseSession> SchoolCourseSessions { get; set; }
        public ICollection<SchoolCourseVideo> SchoolCourseVideos { get; set; }
        public ICollection<SchoolReserve> SchoolReserves { get; set; }
        public SchoolCourse PrerequisiteCourse { get; set; }
        public ICollection<SchoolCourseSkill> Skills { get; set; }
        public ICollection<SchoolCourseInstructor> Instructors { get; set; }
    }
}
