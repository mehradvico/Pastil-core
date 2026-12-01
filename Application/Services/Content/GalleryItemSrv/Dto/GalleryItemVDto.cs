using Application.Common.Dto.Field;
using Application.Services.Filing.PictureSrv.Dto;

namespace Application.Services.Content.GalleryItemSrv.Dto
{
    public class GalleryItemVDto : FullName_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }


        public string Link { get; set; }
        public long? PictureId { get; set; }
        public PictureVDto Picture { get; set; }
        public long GalleryId { get; set; }
    }
}
