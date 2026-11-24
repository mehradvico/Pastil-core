using Application.Common.Dto.Field;
using Application.Services.Filing.PictureSrv.Dto;

namespace Application.Services.Content.StoryItemSrv.Dto
{
    public class StoryTargetVDto : Id_FieldDto
    {
        public string Name { get; set; }
        public PictureVDto Picture { get; set; }
    }
}
