using Application.Common.Dto.Field;

namespace Application.Services.ProviderSrvs.SubscriptionPlanSrv.Dto
{
    public class SubscriptionPlanVDto : Name_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public int Level { get; set; }
        public bool Active { get; set; }
    }
}
