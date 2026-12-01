using Application.Common.Dto.Field;

namespace Application.Services.SchoolSrvs.SchoolPictureSrv.Dto
{
    public class SchoolPictureDto : Id_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long SchoolId { get; set; }
        public long PictureId { get; set; }
        public string Label { get; set; }
    }
}
