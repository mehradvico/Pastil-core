using Application.Common.Dto.Field;

namespace Application.Services.WeekDaySrv.WeekDaySrv.Dto
{
    public class WeekDayVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string Label { get; set; }
        public int Number { get; set; }
    }
}
