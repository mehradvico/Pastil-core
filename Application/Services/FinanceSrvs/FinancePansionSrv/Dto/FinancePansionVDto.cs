using System.Collections.Generic;

namespace Application.Services.FinanceSrvs.FinancePansionSrv.Dto
{
    public class FinancePansionInputDto
    {
        /// <summary>خالی = همه‌ی پانسیون‌های کاربر (فقط ناحیه‌ی ارائه‌دهنده)</summary>
        public long? PansionId { get; set; }
        public bool? Permitted { get; set; }
    }

    public class FinancePansionInfoVDto
    {
        public long Id { get; set; }
        public string Name { get; set; }
        public bool? IsDaycare { get; set; }
        public bool Active { get; set; }
        public bool Deleted { get; set; }
        public long? ProviderId { get; set; }

        public decimal DailyCommissionPercent { get; set; }
        public decimal HourlyCommissionPercent { get; set; }
        public bool HasCommission { get; set; }
    }

    /// <summary>گزارش مستقل رزروهای پانسیون و مهد همراه فهرست مراکز.</summary>
    public class FinancePansionVDto
    {
        public int ReserveCount { get; set; }
        public double TotalProviderShare { get; set; }
        public double TotalSiteShare { get; set; }
        public List<FinanceReservationRowVDto> Reservations { get; set; } = new();
        public List<FinancePansionInfoVDto> Pansions { get; set; } = new List<FinancePansionInfoVDto>();
    }
}
