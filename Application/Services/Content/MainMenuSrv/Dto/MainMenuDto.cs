using Application.Common.Dto.Field;
using Application.Services.Filing.PictureSrv.Dto;
using System.ComponentModel.DataAnnotations;

namespace Application.Services.Content.MainMenuSrv.Dto
{
    public class MainMenuDto : FullName_FieldDto
    {
        public string Url { get; set; }
        public long? PictureId { get; set; }

        [Range(0, int.MaxValue)]
        public int Priority { get; set; }

        public bool Active { get; set; }
        public PictureVDto Picture { get; set; }
    }
}
