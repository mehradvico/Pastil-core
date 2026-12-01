using Application.Common.Dto.Field;

namespace Application.Services.WeekDaySrv.WeekDaySrv.Dto
{
    public class WeekDayDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string Label { get; set; }
        public int Number { get; set; }
    }
}
