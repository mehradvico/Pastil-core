using Application.Common.Dto.Field;

namespace Application.Services.Content.StaticPageSrv.Dto
{
    public class StaticPageDto : FullName_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }


        public string Label { get; set; }

    }
}

