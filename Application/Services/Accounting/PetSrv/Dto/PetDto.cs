using Application.Common.Dto.Field;

namespace Application.Services.Accounting.PetSrv.Dto
{
    public class PetDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string Label { get; set; }
        public string Slug { get; set; }
        public bool Active { get; set; }
        public int Priority { get; set; }
    }
}
