using Entities.Entities.CommonField;
using System;
using System.Collections.Generic;

namespace Entities.Entities.SchoolField
{
    public class SchoolCourseLiveSession : Id_Field
    {
        public long SchoolCourseSessionId { get; set; }
        public string RoomName { get; set; }
        public int StatusId { get; set; }
        public DateTime? StartedDate { get; set; }
        public DateTime? EndedDate { get; set; }

        public bool WantsRecording { get; set; }
        public string RecordingName { get; set; }
        public string RecordingDescription { get; set; }

        public int RecordingStatusId { get; set; }
        public string EgressId { get; set; }
        public long? SchoolCourseVideoId { get; set; }

        public SchoolCourseSession SchoolCourseSession { get; set; }
        public SchoolCourseVideo SchoolCourseVideo { get; set; }
        public ICollection<SchoolLiveComment> SchoolLiveComments { get; set; }
    }
}
