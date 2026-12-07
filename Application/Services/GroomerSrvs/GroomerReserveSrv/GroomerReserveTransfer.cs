using Application.Common.Helpers;
using Application.Services.Order.RebateSrv;
using Application.Services.ReservationTransferSrv;
using Application.Services.GroomerSrvs.GroomerReserveSrv.Dto;
using Entities.Entities.GroomerField;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.GroomerSrvs.GroomerReserveSrv;

public partial class GroomerReserveService
{
    internal async Task<TransferPlan> PlanTransferAsync(Source source, long venueId, DateTime start,
        IReadOnlyList<long> packageIds, bool candidate, CancellationToken ct)
    {
        var r = (GroomerReserve)source.Row;
        var (set, error) = await BuildSetAsync(packageIds, venueId);
        if (error != null) throw new TransferException(error);
        var primary = set.Primary;
        var pet = r.UserPet;
        var accepted = _context.GroomerPets.Where(p => p.GroomerId == venueId && !p.Deleted);
        var petTypes = await accepted.Select(p => p.PetId).Distinct().ToListAsync(ct);
        if (pet == null || pet.Deleted || pet.UserId != r.BookerId || (petTypes.Count > 0 && !petTypes.Contains(pet.PetId)))
            throw new TransferException(Resource.Notification.GroomerReservePetTypeNotAccepted);
        if (set.Packages.Any(p => !VenuePetSizes.Matches(p.PetSize, pet.Size)))
            throw new TransferException(Resource.Notification.GroomerReservePetSizeMismatch);
        var modeError = await ValidateModeAsync(new GroomerReserveInputDto
        {
            IsHomeService = r.IsHomeService, PickupRequested = r.PickupRequested, AddressId = r.AddressId
        }, primary, r.BookerId);
        if (modeError != null) throw new TransferException(modeError);
        if (!candidate && !set.Packages.Select(p => p.AssistanceId).SequenceEqual(source.Packages.Select(p => p.AssistanceId)))
            throw new TransferException("برای هر خدمت رزرو، یک بسته از همان خدمت در مقصد انتخاب کنید.");
        if (start <= DateTime.Now) throw new TransferException(Resource.Notification.GroomerReserveTimeInPast);
        var duration = set.Packages.Sum(p => GroomerReserveRules.EffectiveDuration(p.DurationMinutes));
        if (duration > GroomerReserveRules.MaxTotalMinutes) throw new TransferException(Resource.Notification.GroomerReserveTooLong);
        var end = start.AddMinutes(duration);
        var slot = await CheckSlotAsync(venueId, start, end, null, r.UserPetId, true, r.Id, primary.MaxConcurrentPets, ignoreWorkingHours: true);
        if (slot.Error != null) throw new TransferException(slot.Error);

        var destination = await _context.Groomers.AsNoTracking().SingleAsync(x => x.Id == venueId, ct);
        var ids = set.Packages.Select(p => p.Id).ToList();
        var labels = await _context.GroomerServicePackages.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.GroomerService.CommissionPercent }).ToDictionaryAsync(p => p.Id, ct);
        var items = set.Packages.Select(p => new GroomerReserveItem
        {
            GroomerReserveId = r.Id, GroomerServiceId = p.GroomerServiceId, GroomerServicePackageId = p.Id,
            PackagePrice = p.Price,
            OnlineAmount = GroomerReserveRules.Deposit(p.Price, p.PrePaymentPrice),
            DurationMinutes = GroomerReserveRules.EffectiveDuration(p.DurationMinutes),
            CommissionPercent = GroomerReserveRules.ResolveCommission(labels[p.Id].CommissionPercent, destination.CommissionPercent),
        }).ToList();
        var pickupFee = r.PickupRequested ? primary.PickupFee : 0;
        var price = items.Sum(i => i.PackagePrice) + pickupFee;
        var online = items.Sum(i => i.OnlineAmount) + pickupFee;
        var parts = items.Select(i => (Weight: i.OnlineAmount, Percent: i.CommissionPercent)).ToList();
        if (pickupFee > 0) parts.Add((pickupFee, destination.CommissionPercent));
        var grossSite = GroomerReserveRules.AllocateCommission(online, parts).Sum(s => s.Site);

        var serviceLines = items.Select((item, index) => new VenueServiceDiscounts.Line(item.GroomerServiceId,
            set.Packages[index].AssistanceId, item.GroomerServicePackageId, item.OnlineAmount, item.CommissionPercent)).ToList();
        if (pickupFee > 0)
            serviceLines.Add(new(0, 0, 0, pickupFee, destination.CommissionPercent));

        async Task Apply(TransferDiscount rebate)
        {
            var old = r.Items.ToList();
            _context.GroomerReserveItems.RemoveRange(old);
            await _context.SaveChangesAsync(ct);
            _context.GroomerReserveItems.AddRange(items);
            r.GroomerId = venueId;
            r.GroomerServiceId = primary.GroomerServiceId;
            r.GroomerServicePackageId = primary.Id;
            r.GroomerTimeId = slot.GroomerTimeId;
            r.AssigneeUserId = null;
            r.OriginalDoDate ??= r.DoDate;
            r.DoDate = start;
            r.EndDate = end;
            r.DurationMinutes = duration;
            r.RescheduleCount++;
            var now = DateTime.Now;
            r.LastRescheduleDate = now;
            r.OwnerDecision = (int)GroomerReserveOwnerDecisionEnum.Pending;
            r.OwnerDecisionDate = null;
            r.OwnerDecisionReason = null;
            r.OwnerApprovalDeadline = GroomerReserveRules.Deadline(now, start);
            r.PackagePrice = items.Sum(i => i.PackagePrice);
            r.Price = price;
            r.OnlineAmount = online;
            r.PaymentPrice = online - rebate.Amount;
            r.RebatePrice = rebate.Amount;
            r.RebateId = rebate.Id;
            r.ServiceRebateQuoted = rebate.ItemShares != null;
            r.PickupFee = pickupFee;
            var shares = rebate.ItemShares ?? (rebate.SiteFundedPercent.HasValue
                ? VenueFundedRebateRules.Allocate(GroomerReserveRules.AllocateCommission(online, parts), rebate.Amount, rebate.SiteFundedPercent.Value)
                : GroomerReserveRules.AllocateCommission(r.PaymentPrice, parts));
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

        var packages = items.Select((i, n) => new TransferPackage(i.GroomerServicePackageId,
            labels[i.GroomerServicePackageId].Name, set.Packages[n].AssistanceId, i.PackagePrice)).ToList();
        return new TransferPlan(start, end, price, online, slot.Available, primary.GroomerServiceId, primary.AssistanceId,
            packages, Apply, online > 0 ? (decimal)grossSite * 100m / (decimal)online : 0) { ServiceLines = serviceLines };
    }
}
