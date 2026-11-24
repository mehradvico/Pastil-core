using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.CoachSrvs.CoachReserveSrv;
using Application.Services.GroomerSrvs.GroomerReserveSrv;
using Entities.Entities;
using Entities.Entities.ProviderField;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;

namespace Api.Areas.Admin.Controllers
{
    [Area("Admin"), Route("api/[area]/[controller]"), ApiController,
     Authorize(Policy = global::Api.Authorization.PolicyNames.AdminOnly)]
    public class DashboardController : ControllerBase
    {
        private const int RecentLimit = 5;
        private readonly IDataBaseContext _context;

        public DashboardController(IDataBaseContext context) => _context = context;

        [HttpGet]
        [ProducesResponseType(typeof(BaseResultDto<DashboardDto>), StatusCodes.Status200OK)]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Get(CancellationToken ct)
        {
            var orders = _context.ProductOrders.AsNoTracking().Where(item => item.IsPaid && !item.Deleted
                && item.CancelledDate == null && item.ProductOrderStateId != (long)ProductOrderStateEnum.ProductOrderState_Canceled
                && (item.ProductOrderStatusId == (long)ProductOrderStatusEnum.ProductOrderStatus_Proccess
                    || item.ProductOrderStatusId == (long)ProductOrderStatusEnum.ProductOrderStatus_Send
                    || item.ProductOrderStatusId == (long)ProductOrderStatusEnum.ProductOrderStatus_Delivered));
            var clinics = _context.ClinicReserves.AsNoTracking().Where(item => item.IsReserved && !item.IsCancel
                && (item.Status == (int)ClinicReserveStatusEnum.Complete
                    || item.OwnerDecision == (int)ClinicReserveOwnerDecisionEnum.Approved));
            var groomers = _context.GroomerReserves.AsNoTracking().Where(item => item.IsReserved && !item.IsCancel
                && (item.Status == (int)GroomerReserveStatusEnum.Complete
                    || item.OwnerDecision == (int)GroomerReserveOwnerDecisionEnum.Approved));
            var coaches = _context.CoachReserves.AsNoTracking().Where(item => item.IsReserved && !item.IsCancel
                && (item.Status == (int)CoachReserveStatusEnum.Complete
                    || item.OwnerDecision == (int)CoachReserveOwnerDecisionEnum.Approved));
            var pansions = _context.PansionReserves.AsNoTracking().Where(item => item.IsReserved && !item.IsCancel
                && (item.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete
                    || item.OwnerDecision == (int)PansionReserveOwnerDecisionEnum.Approved));
            var schools = _context.SchoolReserves.AsNoTracking().Where(item => item.IsReserved && !item.IsCancel
                && (item.StatusId == (int)SchoolReserveStatusEnum.Paid || item.StatusId == (int)SchoolReserveStatusEnum.Started
                    || item.StatusId == (int)SchoolReserveStatusEnum.Complete));
            
            var paidTrips = _context.Trips.AsNoTracking().Where(item => item.IsPaid);
            var trips = paidTrips.Where(item => item.TripStatusId == (long)TripStatusEnum.TripStatus_Accepted
                || item.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted);
            var ai = _context.PastilAiConversations.AsNoTracking().Where(item => !item.Deleted);
            var result = new DashboardDto
            {
                OrderCount = await orders.CountAsync(ct),
                ClinicReserveCount = await clinics.CountAsync(ct),
                GroomerReserveCount = await groomers.CountAsync(ct),
                CoachReserveCount = await coaches.CountAsync(ct),
                PansionReserveCount = await pansions.CountAsync(ct),
                SchoolReserveCount = await schools.CountAsync(ct),
                TripCount = await trips.CountAsync(ct),
                UnassignedTripCount = await paidTrips.CountAsync(item => item.DriverId == null
                    && item.TripStatusId == (long)TripStatusEnum.TripStatus_Requested, ct),
                PastilAiConversationCount = await ai.CountAsync(ct),
                PendingBankCardCount = await _context.UserBankCards.AsNoTracking().CountAsync(item => !item.Deleted && !item.Approved, ct),
                ReportCount = await _context.ProductReports.AsNoTracking().CountAsync(ct),
                SettlementCount = await _context.Settlements.AsNoTracking().CountAsync(ct),
                Network = await ReadNetworkAsync(ct)
            };

            result.Orders = await orders.OrderByDescending(item => item.CreateDate).ThenByDescending(item => item.Id)
                .Take(RecentLimit).Select(item => new DashboardRecentItemDto
                {
                    Id = item.Id, Code = item.OrderCode, IsPaid = item.IsPaid,
                    CustomerName = ((item.User.FirstName ?? "") + " " + (item.User.LastName ?? "")).Trim(),
                    VenueName = item.ProductOrderStores.Where(row => !row.Deleted).OrderBy(row => row.Id).Select(row => row.Store.Name).FirstOrDefault() ?? "",
                    PaymentPrice = item.PaymentPrice, CreatedAt = item.CreateDate,
                    StatusLabel = item.ProductOrderStatus.Name ?? "تأییدشده"
                }).ToListAsync(ct);
            result.ClinicReserves = await clinics.OrderByDescending(item => item.CreateDate).ThenByDescending(item => item.Id)
                .Take(RecentLimit).Select(item => new DashboardRecentItemDto
                {
                    Id = item.Id.ToString(), Code = item.ReserveCode, IsPaid = item.IsReserved,
                    CustomerName = ((item.Booker.FirstName ?? "") + " " + (item.Booker.LastName ?? "")).Trim(),
                    VenueName = item.Clinic.Name, ServiceName = item.ClinicService.Assistance.Name,
                    PaymentPrice = item.PaymentPrice, CreatedAt = item.CreateDate, ScheduledAt = item.DoDate,
                    StatusLabel = item.Status == (int)ClinicReserveStatusEnum.Complete ? "تکمیل‌شده" : "تأییدشده"
                }).ToListAsync(ct);
            result.GroomerReserves = await groomers.OrderByDescending(item => item.CreateDate).ThenByDescending(item => item.Id)
                .Take(RecentLimit).Select(item => new DashboardRecentItemDto
                {
                    Id = item.Id.ToString(), Code = item.ReserveCode, IsPaid = item.IsReserved,
                    CustomerName = ((item.Booker.FirstName ?? "") + " " + (item.Booker.LastName ?? "")).Trim(),
                    VenueName = item.Groomer.Name, ServiceName = item.GroomerService.Assistance.Name,
                    PaymentPrice = item.PaymentPrice, CreatedAt = item.CreateDate, ScheduledAt = item.DoDate,
                    StatusLabel = item.Status == (int)GroomerReserveStatusEnum.Complete ? "تکمیل‌شده" : "تأییدشده"
                }).ToListAsync(ct);
            result.CoachReserves = await coaches.OrderByDescending(item => item.CreateDate).ThenByDescending(item => item.Id)
                .Take(RecentLimit).Select(item => new DashboardRecentItemDto
                {
                    Id = item.Id.ToString(), Code = item.ReserveCode, IsPaid = item.IsReserved,
                    CustomerName = ((item.Booker.FirstName ?? "") + " " + (item.Booker.LastName ?? "")).Trim(),
                    VenueName = item.Coach.Name, ServiceName = item.CoachService.Assistance.Name,
                    PaymentPrice = item.PaymentPrice, CreatedAt = item.CreateDate, ScheduledAt = item.DoDate,
                    StatusLabel = item.Status == (int)CoachReserveStatusEnum.Complete ? "تکمیل‌شده" : "تأییدشده"
                }).ToListAsync(ct);
            result.PansionReserves = await pansions.OrderByDescending(item => item.CreateDate).ThenByDescending(item => item.Id)
                .Take(RecentLimit).Select(item => new DashboardRecentItemDto
                {
                    Id = item.Id.ToString(), Code = item.ReserveCode, IsPaid = item.IsReserved,
                    CustomerName = ((item.Booker.FirstName ?? "") + " " + (item.Booker.LastName ?? "")).Trim(),
                    VenueName = item.Pansion.Name,
                    ServiceName = item.SchoolCreateDate != null ? "مهد پت" : "اقامت پانسیون",
                    PaymentPrice = item.PaymentPrice, CreatedAt = item.CreateDate, ScheduledAt = item.FromDate ?? item.SchoolCreateDate,
                    StatusLabel = item.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete ? "تکمیل‌شده" : "تأییدشده"
                }).ToListAsync(ct);
            result.SchoolReserves = await schools.OrderByDescending(item => item.CreateDate).ThenByDescending(item => item.Id)
                .Take(RecentLimit).Select(item => new DashboardRecentItemDto
                {
                    Id = item.Id.ToString(), Code = item.ReserveCode, IsPaid = item.IsReserved,
                    CustomerName = ((item.Booker.FirstName ?? "") + " " + (item.Booker.LastName ?? "")).Trim(),
                    VenueName = item.SchoolCourse.School.Name, ServiceName = item.SchoolCourse.Name,
                    PaymentPrice = item.PaymentPrice, CreatedAt = item.CreateDate, ScheduledAt = item.ScheduledAt,
                    StatusLabel = item.StatusId == (int)SchoolReserveStatusEnum.Complete ? "تکمیل‌شده" :
                        item.StatusId == (int)SchoolReserveStatusEnum.Started ? "دوره شروع شده" : "تأییدشده"
                }).ToListAsync(ct);
            
            result.Trips = await trips.OrderByDescending(item => item.CreateDate).ThenByDescending(item => item.Id)
                .Take(RecentLimit).Select(item => new DashboardRecentItemDto
                {
                    Id = item.Id.ToString(), Code = "TRIP-" + item.Id, IsPaid = item.IsPaid,
                    CustomerName = ((item.User.FirstName ?? "") + " " + (item.User.LastName ?? "")).Trim(),
                    VenueName = item.Driver == null ? "بدون راننده" : item.Driver.Name,
                    PaymentPrice = item.PaymentPrice, CreatedAt = item.CreateDate, ScheduledAt = item.ScheduledDepartureAt,
                    StatusLabel = item.TripStatus.Name
                }).ToListAsync(ct);
            result.PastilAiConversations = await ai.OrderByDescending(item => item.UpdateDateUtc).ThenByDescending(item => item.Id)
                .Take(RecentLimit).Select(item => new DashboardAiItemDto
                {
                    Id = item.Id, Title = item.Title,
                    CustomerName = ((item.User.FirstName ?? "") + " " + (item.User.LastName ?? "")).Trim(),
                    MessageCount = item.Messages.Count(), UpdatedAtUtc = item.UpdateDateUtc
                }).ToListAsync(ct);
            result.Settlements = await _context.Settlements.AsNoTracking().OrderByDescending(item => item.CreateDate).ThenByDescending(item => item.Id)
                .Take(RecentLimit).Select(item => new DashboardSettlementItemDto
                {
                    Id = item.Id, ProviderId = item.ProviderId, StoreId = item.StoreId,
                    RecipientName = item.Provider != null ? ((item.Provider.User.FirstName ?? "") + " " + (item.Provider.User.LastName ?? "")).Trim()
                        : item.Store != null ? item.Store.Name : "",
                    PaidPrice = item.PaidPrice, ItemCount = item.ItemCount, CreatedAt = item.CreateDate
                }).ToListAsync(ct);
            result.GeneratedAtUtc = DateTime.UtcNow;
            return Ok(new BaseResultDto<DashboardDto>(true, result));
        }

        private async Task<DashboardNetworkDto> ReadNetworkAsync(CancellationToken ct)
        {
            var providers = _context.Providers.AsNoTracking().Where(item => item.Active && item.Approved && !item.Deleted
                && !item.User.Deleted && !item.User.Locked);
            var storeProviders = ProviderIdsForRole(providers, ProviderRoleLabels.Store);
            var clinicProviders = ProviderIdsForRole(providers, ProviderRoleLabels.Clinic);
            var groomerProviders = ProviderIdsForRole(providers, ProviderRoleLabels.Groomer);
            var coachProviders = ProviderIdsForRole(providers, ProviderRoleLabels.Coach);
            var pansionProviders = ProviderIdsForRole(providers, ProviderRoleLabels.Pansion);
            var schoolProviders = ProviderIdsForRole(providers, ProviderRoleLabels.School);
            // Active/approved legacy stores are verified venues in StoreService. Their unknown owners do not enter ProviderCount.
            var stores = _context.Stores.AsNoTracking().Where(item => item.Active && item.Approved && !item.Deleted
                && (!item.ProviderId.HasValue || storeProviders.Contains(item.ProviderId.Value)));
            var clinics = _context.Clinics.AsNoTracking().Where(item => item.Active && item.Approved && !item.Deleted
                && !item.Owner.Deleted && !item.Owner.Locked
                && (item.ProviderId.HasValue ? clinicProviders.Contains(item.ProviderId.Value)
                    : item.Owner.Provider == null || clinicProviders.Contains(item.Owner.Provider.Id)));
            var groomers = _context.Groomers.AsNoTracking().Where(item => item.Active && item.Approved && !item.Deleted
                && !item.Owner.Deleted && !item.Owner.Locked
                && (item.ProviderId.HasValue ? groomerProviders.Contains(item.ProviderId.Value)
                    : item.Owner.Provider == null || groomerProviders.Contains(item.Owner.Provider.Id)));
            var coaches = _context.Coaches.AsNoTracking().Where(item => item.Active && item.Approved && !item.Deleted
                && !item.Owner.Deleted && !item.Owner.Locked
                && (item.ProviderId.HasValue ? coachProviders.Contains(item.ProviderId.Value)
                    : item.Owner.Provider == null || coachProviders.Contains(item.Owner.Provider.Id)));
            var pansions = _context.Pansions.AsNoTracking().Where(item => item.Active && item.Approve && !item.Deleted
                && item.ProviderId.HasValue && pansionProviders.Contains(item.ProviderId.Value));
            var schools = _context.Schools.AsNoTracking().Where(item => item.Active && item.Approve && !item.Deleted
                && item.ProviderId.HasValue && schoolProviders.Contains(item.ProviderId.Value));
            var owners = providers.Select(item => item.UserId)
                .Union(clinics.Where(item => !item.ProviderId.HasValue).Select(item => item.OwnerId))
                .Union(groomers.Where(item => !item.ProviderId.HasValue).Select(item => item.OwnerId))
                .Union(coaches.Where(item => !item.ProviderId.HasValue).Select(item => item.OwnerId));
            var result = new DashboardNetworkDto
            {
                ProviderCount = await owners.CountAsync(ct),
                StoreCount = await stores.CountAsync(ct),
                ClinicCount = await clinics.CountAsync(ct),
                GroomerCount = await groomers.CountAsync(ct),
                CoachCount = await coaches.CountAsync(ct),
                PansionCount = await pansions.CountAsync(ct),
                SchoolCount = await schools.CountAsync(ct),
                StoreTypes = await stores.GroupBy(item => new { item.TypeId, item.Type.Name })
                    .Select(group => new DashboardStoreTypeDto { Id = group.Key.TypeId, Name = group.Key.Name, Count = group.Count() })
                    .OrderBy(item => item.Id).ToListAsync(ct)
            };
            result.VenueCount = result.StoreCount + result.ClinicCount + result.GroomerCount + result.CoachCount
                + result.PansionCount + result.SchoolCount;
            return result;
        }

        private static IQueryable<long> ProviderIdsForRole(IQueryable<global::Entities.Entities.ProviderField.Provider> providers, string label) => providers
            .Where(item => item.RoleAssignments.Any(role => role.Approved && !role.Deleted
                && role.ProviderRole.Active && !role.ProviderRole.Deleted && role.ProviderRole.Label == label))
            .Select(item => item.Id);

    }
}
