using Application.Common.Dto.Field;
using Application.Services.Dto;
using Application.Services.ProviderSrvs.ProviderRoleAssignmentSrv.Dto;
using Application.Services.ProviderSrvs.ProviderSubscriptionSrv.Dto;
using System;
using System.Collections.Generic;

namespace Application.Services.ProviderSrvs.ProviderSrv.Dto
{
    public class ProviderVDto : Id_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long UserId { get; set; }
        public bool Active { get; set; }
        public bool Approved { get; set; }
        public DateTime CreateDate { get; set; }
        public string Note { get; set; }
        // شمار مراکز به تفکیک نوع (ProviderService.FillVenueCounts)
        public int StoreCount { get; set; }
        public int GroomerCount { get; set; }
        public int ClinicCount { get; set; }
        public int CoachCount { get; set; }
        public int SchoolCount { get; set; }
        public int PansionCount { get; set; }
        public int VenueCount { get; set; }

        public UserMinVDto User { get; set; }
        public List<ProviderRoleAssignmentVDto> RoleAssignments { get; set; }
        /// <summary>اشتراک جاری (بالاترین سطح در بین دوره‌های فعال)؛ null = بدون اشتراک.</summary>
        public ProviderSubscriptionVDto CurrentSubscription { get; set; }
    }
}
