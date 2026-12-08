using Application.Services.Content.StoryItemSrv.Dto;

namespace Application.Services.Content.StoryGroupSrv.Dto
{
    public class StoryGroupHomeVDto
    {
        public StoryGroupVDto Group { get; set; }
        public int ItemCount { get; set; }
        public StoryItemVDto FirstItem { get; set; }
    }
}
