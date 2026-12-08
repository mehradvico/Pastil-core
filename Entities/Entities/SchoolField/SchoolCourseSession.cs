using Entities.Entities.CommonField;
using System;

namespace Entities.Entities.SchoolField
{
    public class SchoolCourseSession : Id_Field
    {
        public System.DateTime UpdateDate { get; set; }

        public long SchoolCourseId { get; set; }
        public DateTime SessionDate { get; set; }
        public string StartTime { get; set; }
        public string EndTime { get; set; }
        public string MeetingUrl { get; set; }
        public DateTime? StartingPushSentDate { get; set; }
        public DateTime? ReminderPushSentDate { get; set; }
        public DateTime? DayReminderPushSentDate { get; set; }
        public bool Active { get; set; }
        public bool Deleted { get; set; }

        public SchoolCourse SchoolCourse { get; set; }
        public SchoolCourseLiveSession LiveSession { get; set; }
    }
}
