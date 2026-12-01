using Application.Common.Dto.Field;
using System.ComponentModel.DataAnnotations;

namespace Application.Services.ProductSrvs.VarietyItemSrv.Dto
{
    public class VarietyItemDto : Name_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        [Display(Name = nameof(Resource.Field.Label), ResourceType = typeof(Resource.Field))]
        [Required(ErrorMessageResourceType = typeof(Resource.Pattern),
         ErrorMessageResourceName = nameof(Resource.Pattern.PleaseInsertT1))]
        public string Label { get; set; }
        public long VarietyId { get; set; }

    }
}
