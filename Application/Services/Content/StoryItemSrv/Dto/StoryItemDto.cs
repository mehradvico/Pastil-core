using Application.Common.Dto.Field;
using Entities.Entities;
using Entities.Entities.PansionField;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.Content.StoryItemSrv.Dto
{
    public class StoryItemDto : Id_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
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
        public int DayCount { get; set; }
        public bool Active { get; set; }
    }
}
