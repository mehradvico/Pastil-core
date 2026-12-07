using Application.Common.Helpers;
using Application.Services.Order.RebateSrv;
using Application.Services.ReservationTransferSrv;
using Application.Services.CoachSrvs.CoachReserveSrv.Dto;
using Entities.Entities.CoachField;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.CoachSrvs.CoachReserveSrv;

public partial class CoachReserveService
{
    internal async Task<TransferPlan> PlanTransferAsync(Source source, long venueId, DateTime start,
        IReadOnlyList<long> packageIds, bool candidate, CancellationToken ct)
    {
        var r = (CoachReserve)source.Row;
        var (set, error) = await BuildSetAsync(packageIds, venueId, r.Mode);
        if (error != null) throw new TransferException(error);
        var primary = set.Primary;
        var pet = r.UserPet;
        var accepted = _context.CoachPets.Where(p => p.CoachId == venueId && !p.Deleted);
        var petTypes = await accepted.Select(p => p.PetId).Distinct().ToListAsync(ct);
        if (pet == null || pet.Deleted || pet.UserId != r.BookerId || (petTypes.Count > 0 && !petTypes.Contains(pet.PetId)))
            throw new TransferException(Resource.Notification.CoachReservePetTypeNotAccepted);
        if (set.Packages.Any(p => !VenuePetSizes.Matches(p.PetSize, pet.Size)))
            throw new TransferException(Resource.Notification.CoachReservePetSizeMismatch);
        var modeError = await ValidateModeAsync(new CoachReserveInputDto
        {
            Mode = r.Mode, AddressId = r.AddressId
        }, primary, r.BookerId);
        if (modeError != null) throw new TransferException(modeError);
        if (!candidate && !set.Packages.Select(p => p.AssistanceId).SequenceEqual(source.Packages.Select(p => p.AssistanceId)))
            throw new TransferException("برای هر خدمت رزرو، یک بسته از همان خدمت در مقصد انتخاب کنید.");
        if (start <= DateTime.Now) throw new TransferException(Resource.Notification.CoachReserveTimeInPast);
        var boarding = IsStay(r.Mode, set);
        if (boarding != r.DailyPrice.HasValue) throw new TransferException("نوع اقامت بستهٔ مقصد با رزرو فعلی یکسان نیست.");
        var duration = boarding ? checked(set.StayDays.Value * 1440) : set.Packages.Sum(p => CoachReserveRules.EffectiveDuration(p.DurationMinutes));
        if (!boarding && duration > CoachReserveRules.MaxTotalMinutes) throw new TransferException(Resource.Notification.CoachReserveTooLong);
        var end = start.AddMinutes(duration);
        var slot = boarding
            ? await CheckBoardingAsync(venueId, start, end, r.UserPetId, true, r.Id, primary.BoardingCapacity, ignoreWorkingHours: true)
            : await CheckSlotAsync(venueId, start, end, null, r.UserPetId, true, r.Id, primary.MaxConcurrentPets, excludeAllSessions: true, ignoreWorkingHours: true);
        if (slot.Error != null) throw new TransferException(slot.Error);

        var sessions = await _context.CoachTrainingSessions.AsNoTracking().Where(x => x.CoachReserveId == r.Id && !x.Cancelled)
            .OrderBy(x => x.ScheduledAt).ThenBy(x => x.SessionNumber).ToListAsync(ct);
        var movedSessions = sessions.Select(s => new TransferSession(s.SessionNumber, s.ScheduledAt, start + (s.ScheduledAt - r.DoDate))).ToList();
        var previousEnd = end;
        foreach (var session in movedSessions)
        {
            if (!candidate && session.Number > (set.SessionCount ?? 0))
                throw new TransferException("بسته‌های مقصد تعداد جلسات برنامه‌ریزی‌شده را پوشش نمی‌دهند.");
            if (session.Number == 1) continue;
            if (boarding || session.To < previousEnd)
                throw new TransferException("مدت بسته‌های جدید با برنامهٔ جلسات رزرو تداخل دارد.");
            previousEnd = session.To.AddMinutes(duration);
            var nextSlot = await CheckSlotAsync(venueId, session.To, previousEnd, null, r.UserPetId, true, r.Id,
                primary.MaxConcurrentPets, excludeAllSessions: true, ignoreWorkingHours: true);
            if (nextSlot.Error != null) throw new TransferException($"جلسهٔ {session.Number}: {nextSlot.Error}");
        }

        var destination = await _context.Coaches.AsNoTracking().SingleAsync(x => x.Id == venueId, ct);
        var ids = set.Packages.Select(p => p.Id).ToList();
        var labels = await _context.CoachServicePackages.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.CoachService.CommissionPercent }).ToDictionaryAsync(p => p.Id, ct);
        var items = set.Packages.Select(p => new CoachReserveItem
        {
            CoachReserveId = r.Id, CoachServiceId = p.CoachServiceId, CoachServicePackageId = p.Id,
            PackagePrice = boarding ? CoachReserveRules.BoardingPackageAmounts(p.Price, p.PrePaymentPrice, p.DailyPrice, p.StayDays).Price : p.Price,
            OnlineAmount = boarding ? CoachReserveRules.BoardingPackageAmounts(p.Price, p.PrePaymentPrice, p.DailyPrice, p.StayDays).OnlineAmount : CoachReserveRules.Deposit(p.Price, p.PrePaymentPrice),
            DurationMinutes = boarding ? duration : CoachReserveRules.EffectiveDuration(p.DurationMinutes),
            CommissionPercent = CoachReserveRules.ResolveCommission(labels[p.Id].CommissionPercent, destination.CommissionPercent),
            PackageName = p.Name, CreateDate = DateTime.Now,
        }).ToList();
        var price = items.Sum(i => i.PackagePrice);
        var online = items.Sum(i => i.OnlineAmount);
        var parts = items.Select(i => (Weight: i.OnlineAmount, Percent: i.CommissionPercent)).ToList();
        var grossSite = CoachReserveRules.AllocateCommission(online, parts).Sum(s => s.Site);

        var serviceLines = items.Select((item, index) => new VenueServiceDiscounts.Line(item.CoachServiceId,
            set.Packages[index].AssistanceId, item.CoachServicePackageId, item.OnlineAmount, item.CommissionPercent)).ToList();

        async Task Apply(TransferDiscount rebate)
        {
            var old = r.Items.ToList();
            _context.CoachReserveItems.RemoveRange(old);
            await _context.SaveChangesAsync(ct);
            _context.CoachReserveItems.AddRange(items);
            r.CoachId = venueId;
            r.CoachServiceId = primary.CoachServiceId;
            r.CoachServicePackageId = primary.Id;
            r.CoachTimeId = slot.CoachTimeId;
            r.AssigneeUserId = null;
            r.OriginalDoDate ??= r.DoDate;
            r.DoDate = start;
            r.CallEndDate = null;
            r.EndDate = end;
            r.DurationMinutes = duration;
            r.RescheduleCount++;
            var now = DateTime.Now;
            r.LastRescheduleDate = now;
            r.OwnerDecision = (int)CoachReserveOwnerDecisionEnum.Pending;
            r.OwnerDecisionDate = null;
            r.OwnerDecisionReason = null;
            r.OwnerApprovalDeadline = CoachReserveRules.Deadline(now, start);
            r.PackagePrice = items.Sum(i => i.PackagePrice);
            r.Price = price;
            r.OnlineAmount = online;
            r.PaymentPrice = online - rebate.Amount;
            r.RebatePrice = rebate.Amount;
            r.RebateId = rebate.Id;
            r.ServiceRebateQuoted = rebate.ItemShares != null;
            r.SessionCount = set.SessionCount;
            r.StayDays = set.StayDays;
            r.DailyPrice = boarding ? set.Packages.Sum(p => p.DailyPrice ?? 0) : null;
            foreach (var session in movedSessions.Where(s => s.From != s.To))
                await _context.CoachTrainingSessions.Where(s => s.CoachReserveId == r.Id && s.SessionNumber == session.Number)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ScheduledAt, session.To)
                        .SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow), ct);
            var shares = rebate.ItemShares ?? (rebate.SiteFundedPercent.HasValue
                ? VenueFundedRebateRules.Allocate(CoachReserveRules.AllocateCommission(online, parts), rebate.Amount, rebate.SiteFundedPercent.Value)
                : CoachReserveRules.AllocateCommission(r.PaymentPrice, parts));
            for (var i = 0; i < items.Count; i++)
            {
                items[i].ProviderShare = shares[i].Provider;
                items[i].SiteShare = shares[i].Site;
            }
            r.ProviderShare = shares.Sum(s => s.Provider);
            r.SiteShare = shares.Sum(s => s.Site);
            r.CommissionPercent = r.PaymentPrice > 0
                ? Math.Round((decimal)r.SiteShare * 100m / (decimal)r.PaymentPrice, 2) : items[0].CommissionPercent;
        }

        var packages = items.Select((i, n) => new TransferPackage(i.CoachServicePackageId,
            labels[i.CoachServicePackageId].Name, set.Packages[n].AssistanceId, i.PackagePrice)).ToList();
        return new TransferPlan(start, end, price, online, slot.Available, primary.CoachServiceId, primary.AssistanceId,
            packages, Apply, online > 0 ? (decimal)grossSite * 100m / (decimal)online : 0) { Sessions = movedSessions, ServiceLines = serviceLines };
    }
}
