using System;
using System.Collections.Generic;

namespace Application.Services.VenueReservationSrv.Dto
{
    public sealed class VenueReservationListPage
    {
        public int PageIndex { get; init; }
        public int PageSize { get; init; }
        public int TotalCount { get; init; }
        public List<VenueReservationListItem> List { get; init; } = new();
    }

    public sealed class VenueReservationListItem
    {
        public long Id { get; init; }
        public bool IsOnline { get; init; }
        public string ReserveCode { get; init; }
        public string VenueName { get; init; }
        public string ServiceName { get; init; }
        public string BookerName { get; init; }
        public string BookerMobile { get; init; }
        public string PetName { get; init; }
        public DateTime CreateDate { get; init; }
        public DateTime? DoDate { get; init; }
        public double PaymentPrice { get; init; }
        public int Status { get; init; }
        public int? OnlineStatus { get; init; }
        public bool NeedsAdminAction { get; init; }
        public int OwnerDecision { get; init; }
        public bool IsReserved { get; init; }
        public bool IsCancel { get; init; }
        public bool CancelledByBooker { get; init; }
    }
}
