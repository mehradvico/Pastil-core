using Application.Common.Dto.Field;
using Application.Services.Filing.PictureSrv.Dto;

namespace Application.Services.ServiceCatalogSrvs.AssistanceSrv.Dto
{
    public class SearchAssistanceDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long? PictureId { get; set; }
        public PictureVDto Picture { get; set; }

    }
}
