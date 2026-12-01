using Application.Common.Dto.Field;

namespace Application.Services.Setting.CodeSrv.Dto
{
    public class CodeVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }


        public string Label { get; set; }

        public string Value { get; set; }


    }
}
