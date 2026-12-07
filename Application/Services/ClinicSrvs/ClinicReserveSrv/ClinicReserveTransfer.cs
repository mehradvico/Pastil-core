using Application.Common.Helpers;
using Application.Services.Order.RebateSrv;
using Application.Services.ReservationTransferSrv;
using Application.Services.ClinicSrvs.ClinicReserveSrv.Dto;
using Entities.Entities.ClinicField;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ClinicSrvs.ClinicReserveSrv;

public partial class ClinicReserveService
{
    internal async Task<TransferPlan> PlanTransferAsync(Source source, long venueId, DateTime start,
        IReadOnlyList<long> packageIds, bool candidate, CancellationToken ct)
    {
        var r = (ClinicReserve)source.Row;
        var (set, error) = await BuildSetAsync(packageIds, venueId, r.Mode);
        if (error != null) throw new TransferException(error);
        var primary = set.Primary;
        var pet = r.UserPet;
        var accepted = _context.ClinicPets.Where(p => p.ClinicId == venueId && !p.Deleted);
        var petTypes = await accepted.Select(p => p.PetId).Distinct().ToListAsync(ct);
        if (pet == null || pet.Deleted || pet.UserId != r.BookerId || (petTypes.Count > 0 && !petTypes.Contains(pet.PetId)))
            throw new TransferException(Resource.Notification.ClinicReservePetTypeNotAccepted);
        if (set.Packages.Any(p => !VenuePetSizes.Matches(p.PetSize, pet.Size)))
            throw new TransferException(Resource.Notification.ClinicReservePetSizeMismatch);
        var modeError = await ValidateModeAsync(new ClinicReserveInputDto
        {
            Mode = r.Mode, AddressId = r.AddressId
        }, primary, r.BookerId);
        if (modeError != null) throw new TransferException(modeError);
        if (!candidate && !set.Packages.Select(p => p.AssistanceId).SequenceEqual(source.Packages.Select(p => p.AssistanceId)))
            throw new TransferException("برای هر خدمت رزرو، یک بسته از همان خدمت در مقصد انتخاب کنید.");
        if (start <= DateTime.Now) throw new TransferException(Resource.Notification.ClinicReserveTimeInPast);
        var duration = set.Packages.Sum(p => ClinicReserveRules.EffectiveDuration(p.DurationMinutes));
        if (duration > ClinicReserveRules.MaxTotalMinutes) throw new TransferException(Resource.Notification.ClinicReserveTooLong);
        var end = start.AddMinutes(duration);
        var slot = await CheckSlotAsync(venueId, start, end, null, r.UserPetId, true, r.Id, primary.MaxConcurrentPets, ignoreWorkingHours: true);
        if (slot.Error != null) throw new TransferException(slot.Error);

        var destination = await _context.Clinics.AsNoTracking().SingleAsync(x => x.Id == venueId, ct);
        var ids = set.Packages.Select(p => p.Id).ToList();
        var labels = await _context.ClinicServicePackages.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.ClinicService.CommissionPercent }).ToDictionaryAsync(p => p.Id, ct);
        var items = set.Packages.Select(p => new ClinicReserveItem
        {
            ClinicReserveId = r.Id, ClinicServiceId = p.ClinicServiceId, ClinicServicePackageId = p.Id,
            PackagePrice = p.Price,
            OnlineAmount = ClinicReserveRules.Deposit(p.Price, p.PrePaymentPrice),
            DurationMinutes = ClinicReserveRules.EffectiveDuration(p.DurationMinutes),
            CommissionPercent = ClinicReserveRules.ResolveCommission(labels[p.Id].CommissionPercent, destination.CommissionPercent),
            PackageName = p.Name, CreateDate = DateTime.Now,
            Status = (int)Application.Services.ClinicSrvs.ClinicReserveItemSrv.ClinicReserveItemStatusEnum.Pending,
        }).ToList();
        var price = items.Sum(i => i.PackagePrice);
        var online = items.Sum(i => i.OnlineAmount);
        var parts = items.Select(i => (Weight: i.OnlineAmount, Percent: i.CommissionPercent)).ToList();
        var grossSite = ClinicReserveRules.AllocateCommission(online, parts).Sum(s => s.Site);

        var serviceLines = items.Select((item, index) => new VenueServiceDiscounts.Line(item.ClinicServiceId,
            set.Packages[index].AssistanceId, item.ClinicServicePackageId, item.OnlineAmount, item.CommissionPercent)).ToList();

        async Task Apply(TransferDiscount rebate)
        {
            var old = r.Items.Where(i => i.Status != 3).ToList();
            _context.ClinicReserveItems.RemoveRange(old);
            await _context.SaveChangesAsync(ct);
            _context.ClinicReserveItems.AddRange(items);
            r.ClinicId = venueId;
            r.ClinicServiceId = primary.ClinicServiceId;
            r.ClinicServicePackageId = primary.Id;
            r.ClinicTimeId = slot.ClinicTimeId;
            r.AssigneeUserId = null;
            r.OriginalDoDate ??= r.DoDate;
            r.DoDate = start;
            r.CallEndDate = null;
            r.EndDate = end;
            r.DurationMinutes = duration;
            r.RescheduleCount++;
            var now = DateTime.Now;
            r.LastRescheduleDate = now;
            r.OwnerDecision = (int)ClinicReserveOwnerDecisionEnum.Pending;
            r.OwnerDecisionDate = null;
            r.OwnerDecisionReason = null;
            r.OwnerApprovalDeadline = ClinicReserveRules.Deadline(now, start);
            r.PackagePrice = items.Sum(i => i.PackagePrice);
            r.Price = price;
            r.OnlineAmount = online;
            r.PaymentPrice = online - rebate.Amount;
            r.RebatePrice = rebate.Amount;
            r.RebateId = rebate.Id;
            r.ServiceRebateQuoted = rebate.ItemShares != null;
            var shares = rebate.ItemShares ?? (rebate.SiteFundedPercent.HasValue
                ? VenueFundedRebateRules.Allocate(ClinicReserveRules.AllocateCommission(online, parts), rebate.Amount, rebate.SiteFundedPercent.Value)
                : ClinicReserveRules.AllocateCommission(r.PaymentPrice, parts));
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

        var packages = items.Select((i, n) => new TransferPackage(i.ClinicServicePackageId,
            labels[i.ClinicServicePackageId].Name, set.Packages[n].AssistanceId, i.PackagePrice)).ToList();
        return new TransferPlan(start, end, price, online, slot.Available, primary.ClinicServiceId, primary.AssistanceId,
            packages, Apply, online > 0 ? (decimal)grossSite * 100m / (decimal)online : 0) { ServiceLines = serviceLines };
    }
}
