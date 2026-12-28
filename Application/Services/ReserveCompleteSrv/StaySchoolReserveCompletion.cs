using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Services.PansionSrvs.PansionOwnershipSrv;
using Application.Services.PansionSrvs.PansionReserveSrv;
using Application.Services.SchoolSrvs.SchoolOwnershipSrv;
using Entities.Entities;
using Entities.Entities.CommonField;
using Application.Services.SchoolSrvs.SchoolReserveSrv;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Application.Common.Interface;
using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ReserveCompleteSrv
{
    public class ExtraPackageInput
    {
        public string Name { get; set; }
        public double Price { get; set; }
        public bool Active { get; set; } = true;
    }
    public class StaySchoolRescheduleDto
    {
        public DateTime NewDate { get; set; }
        public string NewStartTime { get; set; }
    }

    /// <summary>Additional services never replace the underlying stay or course enrollment.</summary>
    public partial class StaySchoolReserveCompletion
    {
        private readonly IDataBaseContext _context;
        private readonly ILogger<StaySchoolReserveCompletion> _logger;
        public StaySchoolReserveCompletion(IDataBaseContext context, ILogger<StaySchoolReserveCompletion> logger = null)
        {
            _context = context;
            _logger = logger ?? NullLogger<StaySchoolReserveCompletion>.Instance;
        }

        public async Task<bool> OwnsVenueAsync(string kind, long venueId, long actor, bool approved = false)
        {
            if (kind == "pansion") return await PansionOwnershipService.OwnedPansionIds(_context, actor, approved).ContainsAsync(venueId);
            if (kind == "school") return (await new SchoolOwnershipService(_context).SchoolOfSchoolAsync(venueId, actor, approved)).HasValue;
            return false;
        }

        public async Task<(long VenueId, bool Exists, bool Paid, bool Cancelled, bool Completed, bool CanComplete)> ScopeAsync(string kind, long id)
        {
            if (kind == "pansion")
            {
                var r = await _context.PansionReserves.AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new { x.PansionId, x.IsReserved, x.IsCancel, x.DoneDate, x.StatusId, x.OwnerDecision, x.StartTime,
                        x.SchoolCreateDate, Date = x.FromDate ?? x.SchoolCreateDate }).FirstOrDefaultAsync();
                if (r == null) return default;
                var complete = r.DoneDate.HasValue || r.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete;
                var due = r.Date;
                if (r.SchoolCreateDate.HasValue && TimeSpan.TryParse(r.StartTime, out var start)) due = r.SchoolCreateDate.Value.Date + start;
                return (r.PansionId, true, r.IsReserved, r.IsCancel, complete,
                    r.IsReserved && !r.IsCancel && !complete && PansionReserveApprovalRules.CanComplete(r.OwnerDecision)
                    && (!due.HasValue || due <= DateTime.Now));
            }
            if (kind == "school")
            {
                var r = await _context.SchoolReserves.AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new { x.SchoolCourse.SchoolId, x.IsReserved, x.IsCancel, x.DoneDate, x.StatusId, x.ScheduledAt, x.OwnerDecision }).FirstOrDefaultAsync();
                if (r == null) return default;
                var complete = r.DoneDate.HasValue || r.StatusId == (int)SchoolReserveStatusEnum.Complete;
                return (r.SchoolId, true, r.IsReserved, r.IsCancel, complete,
                    r.IsReserved && !r.IsCancel && !complete &&
                    (r.OwnerDecision == SchoolReserveRules.AcceptanceNotRequired || r.OwnerDecision == SchoolReserveRules.Accepted) &&
                    (!r.ScheduledAt.HasValue || r.ScheduledAt <= DateTime.Now));
            }
            return default;
        }

        public async Task<BaseResultDto<object>> GetAsync(string kind, long id, long? actor)
        {
            var scope = await ScopeAsync(kind, id);
            if (!scope.Exists || (kind == "pansion" && actor.HasValue && !scope.Paid))
                return Fail(Resource.Notification.NothingFound);
            if (actor.HasValue && !await OwnsVenueAsync(kind, scope.VenueId, actor.Value)) return Fail(Resource.Notification.AccessDenied);
            var items = await _context.ReserveExtraPackageItems.AsNoTracking().Where(x => x.Kind == kind && x.ReserveId == id)
                .OrderBy(x => x.Id).Select(x => new { x.Id, x.PackageId, PackageName = x.Name, x.Price, x.Removed, x.RemovalReason, x.ChangedAt }).ToListAsync();
            IVenueCompletableReserve r = kind == "pansion"
                ? await _context.PansionReserves.AsNoTracking().FirstAsync(x => x.Id == id)
                : await _context.SchoolReserves.AsNoTracking().FirstAsync(x => x.Id == id);
            var basePrice = kind == "pansion" ? ((Entities.Entities.PansionField.PansionReserve)r).Price
                : ((Entities.Entities.SchoolField.SchoolReserve)r).Price;
            var online = kind == "pansion"
                ? ((Entities.Entities.PansionField.PansionReserve)r).PaymentPrice + ((Entities.Entities.PansionField.PansionReserve)r).RebatePrice
                : ((Entities.Entities.SchoolField.SchoolReserve)r).PaymentPrice + ((Entities.Entities.SchoolField.SchoolReserve)r).RebatePrice;
            var schedule = await LoadScheduleAsync(kind, id);
            var canReschedule = actor.HasValue && schedule?.Active == true && (schedule.CurrentStart == null || schedule.CurrentStart > DateTime.Now)
                && await schedule.CanManageAsync(actor.Value);
            var pendingReschedule = schedule == null ? null : await Changes(kind).PendingAsync(id, schedule.CurrentStart, schedule.Active);
            return new(true, new { ReserveId = id, Kind = kind, scope.VenueId, CanEdit = !actor.HasValue && !scope.Completed && !scope.Cancelled,
                CurrentStart = schedule?.CurrentStart, CanReschedule = canReschedule, PendingReschedule = pendingReschedule,
                scope.CanComplete, Items = items, ExtraPackageTotal = items.Where(x => !x.Removed).Sum(x => x.Price),
                BasePrice = basePrice, OnlineAmount = online,
                r.FinalAmount, r.ReceivedAtVenue, r.NotReceived, r.DebtAmount, r.DebtPaidDate, r.CompleteDetail, r.DoneDate,
                SiteShare = scope.Completed ? r.SiteShare : 0,
                ProviderShare = scope.Completed ? r.ProviderShare : 0,
                CommissionCalculated = scope.Completed,
                FinalSiteShare = scope.Completed ? r.SiteShare : 0,
                FinalProviderShare = scope.Completed ? Math.Max(0, (r.FinalAmount ?? basePrice) - r.SiteShare) : 0,
                SettlementBalance = scope.Completed ? r.ProviderShare : 0 });
        }

        public async Task<BaseResultDto<object>> CatalogAsync(string kind, long venueId, long? actor)
        {
            if (kind != "pansion" && kind != "school") return Fail(Resource.Notification.InvalidData);
            if (actor.HasValue && !await OwnsVenueAsync(kind, venueId, actor.Value)) return Fail(Resource.Notification.AccessDenied);
            return new(true, await _context.ReserveExtraPackages.AsNoTracking().Where(x => x.Kind == kind && x.VenueId == venueId)
                .OrderBy(x => x.Id).Select(x => new { x.Id, x.Name, x.Price, x.Active }).ToListAsync());
        }

        public async Task<BaseResultDto<object>> SaveCatalogAsync(string kind, long venueId, long? actor, long? packageId, ExtraPackageInput dto)
        {
            if (kind != "pansion" && kind != "school") return Fail(Resource.Notification.InvalidData);
            if (actor.HasValue && !await OwnsVenueAsync(kind, venueId, actor.Value, true)) return Fail(Resource.Notification.AccessDenied);
            if (dto == null || string.IsNullOrWhiteSpace(dto.Name) || dto.Name.Trim().Length > 300
                || !double.IsFinite(dto.Price) || dto.Price < 0 || dto.Price > 1e15) return Fail(Resource.Notification.InvalidData);
            var row = packageId.HasValue ? await _context.ReserveExtraPackages.AsTracking()
                .FirstOrDefaultAsync(x => x.Id == packageId && x.Kind == kind && x.VenueId == venueId) : null;
            if (packageId.HasValue && row == null) return Fail(Resource.Notification.NothingFound);
            if (row == null)
            {
                row = new ReserveExtraPackage { Kind = kind, VenueId = venueId };
                await _context.ReserveExtraPackages.AddAsync(row);
            }
            row.Name = dto.Name.Trim(); row.Price = dto.Price; row.Active = dto.Active;
            await _context.SaveChangesAsync();
            return new(true, new { row.Id, row.Name, row.Price, row.Active });
        }

        public async Task<BaseResultDto<object>> ChangeExtrasAsync(string kind, long id, ReserveCompletionPackageChanges changes, long? actor,
            bool duringCompletion = false)
        {
            if (actor.HasValue && !duringCompletion) return Fail(Resource.Notification.AccessDenied);
            await using var tx = _context.CurrentTransaction == null ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null;
            await _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{id}");
            var scope = await ScopeAsync(kind, id);
            if (!scope.Exists) return Fail(Resource.Notification.NothingFound);
            if (scope.Completed || scope.Cancelled) return Fail(Resource.Notification.ThisReserveIsCompleted);
            if (actor.HasValue && (!scope.CanComplete || !await OwnsVenueAsync(kind, scope.VenueId, actor.Value))) return Fail(Resource.Notification.AccessDenied);
            var add = changes?.AddPackageIds ?? Array.Empty<long>();
            var remove = changes?.RemovePackageIds ?? Array.Empty<long>();
            if (add.Length > 100 || remove.Length > 100 || add.Concat(remove).Any(x => x <= 0)
                || add.Distinct().Count() != add.Length || remove.Distinct().Count() != remove.Length || add.Intersect(remove).Any()) return Fail(Resource.Notification.InvalidData);
            if (remove.Any() && (string.IsNullOrWhiteSpace(changes.RemovalReason) || changes.RemovalReason.Length > 1000)) return Fail(Resource.Notification.PleaseEnterCancelDetail);
            var active = await _context.ReserveExtraPackageItems.AsTracking().Where(x => x.Kind == kind && x.ReserveId == id && !x.Removed).ToListAsync();
            if (remove.Except(active.Select(x => x.PackageId)).Any() || add.Intersect(active.Select(x => x.PackageId)).Any()) return Fail(Resource.Notification.InvalidData);
            var catalog = await _context.ReserveExtraPackages.AsNoTracking().Where(x => x.Kind == kind && x.VenueId == scope.VenueId && x.Active && add.Contains(x.Id)).ToListAsync();
            if (catalog.Count != add.Length) return Fail(Resource.Notification.InvalidData);
            foreach (var p in catalog) await _context.ReserveExtraPackageItems.AddAsync(new ReserveExtraPackageItem
            { Kind = kind, ReserveId = id, PackageId = p.Id, Name = p.Name, Price = p.Price, ChangedByUserId = actor ?? 0, ChangedAt = DateTime.UtcNow });
            foreach (var row in active.Where(x => remove.Contains(x.PackageId)))
            { row.Removed = true; row.RemovalReason = changes.RemovalReason.Trim(); row.ChangedByUserId = actor ?? 0; row.ChangedAt = DateTime.UtcNow; }
            await _context.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();
            return await GetAsync(kind, id, actor);
        }

        public async Task<BaseResultDto<object>> CompleteAsync(string kind, long id, long? actor, ReserveCompleteDto dto = null)
        {
            await using var tx = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{id}");
            var scope = await ScopeAsync(kind, id);
            if (!scope.Exists) return Fail(Resource.Notification.NothingFound);
            if (actor.HasValue && !await OwnsVenueAsync(kind, scope.VenueId, actor.Value, true)) return Fail(Resource.Notification.AccessDenied);
            if (!scope.CanComplete) return Fail(Resource.Notification.ThisReserveIsCompleted);
            if (await new Application.Services.ReservationTransferSrv.TransferSettlementService(_context).HasOutstandingAsync(kind, id))
                return Fail(Application.Services.ReservationTransferSrv.TransferSettlementService.CollectBeforeCompletion);
            if (kind == "pansion")
            {
                var r = await _context.PansionReserves.AsTracking().Include(x => x.Pansion).FirstAsync(x => x.Id == id);
                await _context.Entry(r).ReloadAsync();
                var percent = r.HourCount > 0 && r.DayCount == 0 ? VenueCommission.Resolve(r.Pansion.HourlyCommissionPercent, r.Pansion.CommissionPercent)
                    : VenueCommission.Resolve(r.Pansion.DailyCommissionPercent, r.Pansion.CommissionPercent);
                var error = await FinishAsync(r, kind, id, actor, r.Price, r.PaymentPrice, r.RebatePrice, percent, dto);
                if (error != null) return Fail(error);
                r.StatusId = (long)PansionReserveStatusEnum.PansionReserveState_Complete;
            }
            else
            {
                var r = await _context.SchoolReserves.AsTracking().Include(x => x.SchoolCourse).ThenInclude(x => x.School).FirstAsync(x => x.Id == id);
                await _context.Entry(r).ReloadAsync();
                var error = await FinishAsync(r, kind, id, actor, r.Price, r.PaymentPrice, r.RebatePrice,
                    VenueCommission.Resolve(r.SchoolCourse.CommissionPercent, r.SchoolCourse.School.CommissionPercent), dto);
                if (error != null) return Fail(error);
                r.StatusId = (int)SchoolReserveStatusEnum.Complete;
            }
            await _context.SaveChangesAsync();
            if (kind == "pansion")
                await new Application.Services.ReservationReviewSrv.CustomerBookingReviews(_context).QueueAsync(kind, id);
            await tx.CommitAsync();
            return await GetAsync(kind, id, actor);
        }

        private async Task<string> FinishAsync(IVenueCompletableReserve r, string kind, long id, long? actor,
            double price, double payment, double rebate, decimal percent, ReserveCompleteDto dto)
        {
            var legacySettled = r.Permitted;
            if (legacySettled && (dto?.PackageChanges?.HasChanges == true || dto?.FinalAmount.HasValue == true && Math.Abs(dto.FinalAmount.Value - price) > 0.01))
                return "این رزرو قبلاً تسویه شده و مبلغ نهایی آن قابل تغییر نیست.";
            if (dto?.PackageChanges?.HasChanges == true)
            {
                if (!dto.FinalAmount.HasValue) return Resource.Notification.InvalidData;
                var changes = await ChangeExtrasAsync(kind, id, dto.PackageChanges, actor, true);
                if (!changes.IsSuccess) return changes.Messages.FirstOrDefault()?.Item1 ?? Resource.Notification.Unsuccess;
            }
            var accepted = price;
            var lastTransfer = await _context.Set<Entities.Entities.ReservationTransferSettlement>().AsNoTracking()
                .Where(s => s.Kind == kind && s.ReserveId == id).OrderByDescending(s => s.TransferId)
                .Select(s => (double?)s.TotalPrice).FirstOrDefaultAsync();
            if (lastTransfer.HasValue)
            {
                price += await _context.ReserveExtraPackageItems.Where(e => e.Kind == kind && e.ReserveId == id && !e.Removed)
                    .SumAsync(e => e.Price);
                accepted = Math.Min(price, lastTransfer.Value + rebate);
            }
            var online = payment + rebate;
            var result = ReserveCompleteRules.Evaluate(price, online, dto, accepted);
            if (result.Error != null) return result.Error;
            var discount = Math.Max(0m, (decimal)online * percent / 100m - (decimal)r.SiteShare);
            var site = (double)Math.Max(0m, Math.Round((decimal)result.FinalAmount * percent / 100m, 0, MidpointRounding.AwayFromZero) - discount);
            r.FinalAmount = result.FinalAmount; r.ReceivedAtVenue = result.ReceivedAtVenue; r.NotReceived = result.NotReceived;
            r.DebtAmount = result.DebtAmount; r.CompleteDetail = result.Detail; r.CompletedByUserId = actor;
            r.DoneDate = DateTime.Now;
            if (!legacySettled)
            {
                r.SiteShare = site; r.ProviderShare = payment - site;
                r.CommissionPercent = percent; r.FinalCommissionApplied = true;
            }
            return null;
        }

        private static BaseResultDto<object> Fail(string error) => new(false, error, null);
    }
}
