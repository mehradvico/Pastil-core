using Application.Common.Dto.Field;
using Application.Services.Filing.PictureSrv.Dto;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Application.Services.ServiceCatalogSrvs.AssistanceSrv.Dto
{
    public class AssistanceDto : FullName_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public bool IsPersonal { get; set; }
        public long? AssistanceGroupId { get; set; }
        public long? PictureId { get; set; }
        public bool Active { get; set; }
        public bool ShowToSite { get; set; }
        public bool IsGrooming { get; set; }
        /// <summary>نقش مالک خدمت (ProviderRole)؛ برای خدمت جدید الزامی است. IsGrooming از روی نقش Groomer تنظیم می‌شود.</summary>
        public long? ProviderRoleId { get; set; }
    }
}
