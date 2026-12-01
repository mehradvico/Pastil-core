using Application.Common.Dto.Field;

namespace Application.Services.Accounting.PetSrv.Dto
{
    public class PetVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string Label { get; set; }
        public string Slug { get; set; }
        public int Priority { get; set; }
    }
}
