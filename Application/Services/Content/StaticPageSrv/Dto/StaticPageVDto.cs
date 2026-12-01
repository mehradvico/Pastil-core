using Application.Common.Dto.Field;

namespace Application.Services.Content.StaticPageSrv.Dto
{
    public class StaticPageVDto : FullName_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }


        public string Label { get; set; }

    }
}
