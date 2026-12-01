using Entities.Entities.CommonField;
using Entities.Entities.PansionField;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Entities.Entities
{
    public class StoryItem : Id_Field
    {
        public System.DateTime UpdateDate { get; set; }

        public string Url { get; set; }

        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        public long? GroomerId { get; set; }
        public long? SchoolId { get; set; }
        public long? ProviderId { get; set; }
        public long? StoreId { get; set; }
        public long? PansionId { get; set; }

        public int Priority { get; set; }

        public long StoryGroupId { get; set; }

        public long? PictureId { get; set; }
        public long? FileId { get; set; }

        public int ViewCount { get; set; }
        public int LikeCount { get; set; }

        public bool Active { get; set; }

        public int DayCount { get; set; }

        public DateTime CreateDate { get; set; }
        public DateTime ExpireDate { get; set; }

        public bool Deleted { get; set; }

        public StoryGroup StoryGroup { get; set; }
        public Picture Picture { get; set; }
        public File File { get; set; }
        public ClinicField.Clinic Clinic { get; set; }
        public CoachField.Coach Coach { get; set; }
        public GroomerField.Groomer Groomer { get; set; }
        public SchoolField.School School { get; set; }
        public ProviderField.Provider Provider { get; set; }
        public Pansion Pansion { get; set; }
        public Store Store { get; set; }

        public ICollection<StoryUserLike> StoryUserLikes { get; set; }
    }
}
