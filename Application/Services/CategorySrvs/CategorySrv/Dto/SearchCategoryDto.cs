using Application.Common.Dto.Field;
using Application.Services.Filing.PictureSrv.Dto;

namespace Application.Services.CategorySrv.Dto
{
    public class SearchCategoryDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string Label { get; set; }
        public string Slug { get; set; }
        public PictureVDto Icon { get; set; }

    }
}
