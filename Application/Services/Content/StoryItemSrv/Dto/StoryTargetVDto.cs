using Application.Common.Dto.Field;
using Application.Services.Filing.PictureSrv.Dto;

namespace Application.Services.Content.StoryItemSrv.Dto
{
    public class StoryTargetVDto : Id_FieldDto
    {
        /// <summary>Server-managed row modification time for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string Name { get; set; }
        public PictureVDto Picture { get; set; }
    }
}
