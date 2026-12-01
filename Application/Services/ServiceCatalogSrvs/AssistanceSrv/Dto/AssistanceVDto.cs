using Application.Common.Dto.Field;
using Application.Services.ServiceCatalogSrvs.AssistanceGroupSrv.Dto;
using Application.Services.Filing.PictureSrv.Dto;

namespace Application.Services.ServiceCatalogSrvs.AssistanceSrv.Dto
{
    public class AssistanceVDto : FullName_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public bool IsPersonal { get; set; }
        public long? AssistanceGroupId { get; set; }
        public long? PictureId { get; set; }
        public bool Active { get; set; }
        public bool ShowToSite { get; set; }
        public bool IsGrooming { get; set; }
        public long? ProviderRoleId { get; set; }
        public string ProviderRoleName { get; set; }
        public string ProviderRoleLabel { get; set; }

        public AssistanceGroupVDto AssistanceGroup { get; set; }
        public PictureVDto Picture { get; set; }
    }
}
