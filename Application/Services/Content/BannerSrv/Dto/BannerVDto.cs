using Application.Common.Dto.Field;
using Application.Services.CategorySrv.Dto;
using Application.Services.Filing.PictureSrv.Dto;

namespace Application.Services.Content.BannerSrv.Dto
{
    public class BannerVDto : FullName_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string Label { get; set; }
        public string Slug { get; set; }

        public string Url { get; set; }
        public int Priority { get; set; }
        public long? PictureId { get; set; }
        public long? Picture2Id { get; set; }
        public int ClickCount { get; set; }
        public long? CategoryId { get; set; }
        public bool Active { get; set; }
        public bool ShowToApp { get; set; }
        public bool ShowToSite { get; set; }
        public CategoryVDto Category { get; set; }
        public PictureVDto Picture { get; set; }
        public PictureVDto Picture2 { get; set; }
    }
}
