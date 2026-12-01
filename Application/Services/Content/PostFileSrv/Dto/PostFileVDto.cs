using Application.Common.Dto.Field;
using Application.Services.Filing.FileSrv.Dto;

namespace Application.Services.Content.PostFileSrv.Dto
{
    public class PostFileVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long FileId { get; set; }
        public string Label { get; set; }
        public FileVDto File { get; set; }

    }
}
