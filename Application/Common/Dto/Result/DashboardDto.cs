using System;
using System.Collections.Generic;

namespace Application.Common.Dto.Result
{
    /// <summary>Read-only operations dashboard. Activity counts and recent rows include paid records only.</summary>
    public class DashboardDto
    {
        public DateTime GeneratedAtUtc { get; set; }
        public int OrderCount { get; set; }
        public int ClinicReserveCount { get; set; }
        public int GroomerReserveCount { get; set; }
        public int CoachReserveCount { get; set; }
        public int PansionReserveCount { get; set; }
        public int SchoolReserveCount { get; set; }
        public int TripCount { get; set; }
        public int UnassignedTripCount { get; set; }
        public int PastilAiConversationCount { get; set; }
        public int PendingBankCardCount { get; set; }
        public int ReportCount { get; set; }
        public int SettlementCount { get; set; }
        public DashboardNetworkDto Network { get; set; } = new();
        public List<DashboardRecentItemDto> Orders { get; set; } = new();
        public List<DashboardRecentItemDto> ClinicReserves { get; set; } = new();
        public List<DashboardRecentItemDto> GroomerReserves { get; set; } = new();
        public List<DashboardRecentItemDto> CoachReserves { get; set; } = new();
        public List<DashboardRecentItemDto> PansionReserves { get; set; } = new();
        public List<DashboardRecentItemDto> SchoolReserves { get; set; } = new();
        public List<DashboardRecentItemDto> Trips { get; set; } = new();
        public List<DashboardAiItemDto> PastilAiConversations { get; set; } = new();
        public List<DashboardSettlementItemDto> Settlements { get; set; } = new();
    }

    public class DashboardNetworkDto
    {
        /// <summary>Distinct eligible modern owner user IDs; never a sum of role counts.</summary>
        public int ProviderCount { get; set; }
        public int VenueCount { get; set; }
        public int StoreCount { get; set; }
        public int ClinicCount { get; set; }
        public int GroomerCount { get; set; }
        public int CoachCount { get; set; }
        public int PansionCount { get; set; }
        public int SchoolCount { get; set; }
        /// <summary>Subsets of StoreCount; must not be added to VenueCount again.</summary>
        public List<DashboardStoreTypeDto> StoreTypes { get; set; } = new();
    }

    public class DashboardStoreTypeDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Count { get; set; }
    }

    public class DashboardRecentItemDto
    {
        public string Id { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string VenueName { get; set; } = string.Empty;
        public string ServiceName { get; set; } = string.Empty;
        public double PaymentPrice { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? ScheduledAt { get; set; }
        public bool IsPaid { get; set; }
        public bool IsCancelled { get; set; }
        public string StatusLabel { get; set; } = string.Empty;
    }

    public class DashboardAiItemDto
    {
        public long Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public int MessageCount { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    public class DashboardSettlementItemDto
    {
        public long Id { get; set; }
        public long? ProviderId { get; set; }
        public long? StoreId { get; set; }
        public string RecipientName { get; set; } = string.Empty;
        public double PaidPrice { get; set; }
        public long ItemCount { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
