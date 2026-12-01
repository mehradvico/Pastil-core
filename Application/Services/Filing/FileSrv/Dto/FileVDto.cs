using Application.Common.Dto.Field;

namespace Application.Services.Filing.FileSrv.Dto
{
    public class FileVDto : Id_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string Url { get; set; }
        public string OrginalName { get; set; }

    }
}
