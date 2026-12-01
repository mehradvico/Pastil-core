using Application.Services.Filing.PictureSrv.Dto;
using System.ComponentModel.DataAnnotations;

namespace Application.Services.ProductSrvs.ProductPictureSrv.Dto
{
    public class ProductPictureDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long ProductId { get; set; }
        [Display(Name = nameof(Resource.Field.Media), ResourceType = typeof(Resource.Field))]
        [Required(ErrorMessageResourceType = typeof(Resource.Pattern),
ErrorMessageResourceName = nameof(Resource.Pattern.PleaseSelectT1))]
        public long PictureId { get; set; }
        [Display(Name = nameof(Resource.Field.Label), ResourceType = typeof(Resource.Field))]

        public string Label { get; set; }
        public PictureVDto Picture { get; set; }

    }
}
