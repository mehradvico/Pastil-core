using Application.Common.Dto.Field;
using Application.Services.Dto;

namespace Application.Services.ProviderSrvs.ProviderSrv.Dto
{
    /// <summary>نمای خلاصه‌ی ارائه‌دهنده برای لیست‌هایی مثل تسویه‌ها (نیازمند Include کاربر).</summary>
    public class ProviderMinVDto : Id_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long UserId { get; set; }
        public bool Active { get; set; }
        public UserMinVDto User { get; set; }
    }
}
