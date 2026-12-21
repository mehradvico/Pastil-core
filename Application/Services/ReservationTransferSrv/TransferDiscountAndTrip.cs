using Application.Common.Dto.LocationPoint;
using Application.Common.Helpers;
using Application.Common.Enumerable.Code;
using Application.Services.Order.RebateSrv;
using Application.Services.TripSrv;
using Application.Services.TripSrv.TripSrv.Dto;
using Entities.Entities;
using Entities.Entities.PansionField;
using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationTransferSrv;

public sealed partial class ReservationTransferService
{
    private async Task<TransferDiscount> DiscountAsync(string kind, Source source, Destination venue, TransferPlan plan, CancellationToken ct)
    {
        var rebateId = source.RebateId ?? await _db.ReservationTransfers.AsNoTracking()
            .Where(x => x.Kind == kind && x.ReserveId == source.Row.Id).OrderBy(x => x.Id).Select(x => x.SourceRebateId).FirstOrDefaultAsync(ct);
        if (rebateId == null) return TransferDiscount.None;
        var code = await _db.Rebate.AsNoTracking().Include(x => x.ClubCoupon).ThenInclude(x => x.RewardRedemption)
            .ThenInclude(x => x.RewardTemplate).ThenInclude(x => x.Targets).SingleOrDefaultAsync(x => x.Id == rebateId, ct);
        if (code == null || !code.Active || code.Deleted || (code.UserId.HasValue && code.UserId != source.Row.BookerId) ||
            code.StartDatetime.Date > DateTime.Today || code.EndDatetime.Date < DateTime.Today ||
            code.ClubCoupon?.ExpiresAt <= DateTimeOffset.UtcNow || (code.IsPriceRebate && code.MinCartPrice > plan.Online)) return TransferDiscount.None;
        var targets = RebateService.TargetsOf(code);
        var venueType = Enum.Parse<ClubRewardTargetTypeEnum>(kind, true);
        if (targets?.Count > 0 && !targets.Any(t => t.TargetType == ClubRewardTargetTypeEnum.Global ||
            (t.TargetType == venueType && t.TargetId == venue.Id) ||
            (t.TargetType == ClubRewardTargetTypeEnum.Assistance && plan.AssistanceId.HasValue && t.TargetId == plan.AssistanceId))) return TransferDiscount.None;
        if (plan.ServiceLines != null && VenueServiceDiscounts.IsScoped(code))
        {
            if (!VenueFundedRebateRules.IsFundedBy(code, venueType, venue.Id))
                return TransferDiscount.None;
            var scopedAmount = VenueServiceDiscounts.ScopedAmount(code, plan.ServiceLines);
            return scopedAmount > 0
                ? new TransferDiscount(code.Id, scopedAmount, VenueFundedRebateRules.SitePercent(code))
                    { ItemShares = VenueServiceDiscounts.Allocate(code, plan.ServiceLines, scopedAmount) }
                : TransferDiscount.None;
        }
        if (!RebateService.MatchesScope(code, plan.ServiceId, plan.AssistanceId, kind == "school" ? plan.Packages[0].Id : null,
            source.Row is PansionReserve p ? p.SchoolCreateDate.HasValue : null)) return TransferDiscount.None;
        var value = code.IsPriceRebate ? code.PriceValue : Math.Round(plan.Online * code.PriceValue / 100);
        var amount = Math.Clamp(RebateService.ApplyClubMaximum(code, value), 0, plan.Online);
        decimal? funded = VenueFundedRebateRules.IsFundedBy(code, venueType, venue.Id) ? VenueFundedRebateRules.SitePercent(code) : null;
        if (amount <= 0 || funded.HasValue && !VenueFundedRebateRules.CanFund(plan.Online, amount,
                (double)((decimal)plan.Online * plan.GrossSitePercent / 100m), funded.Value)) return TransferDiscount.None;
        return new(code.Id, amount, funded);
    }

    private sealed record TripChange(long? Id, DateTime? Departure, double? Price, string Description, string Conflict, Action Apply);

    private IQueryable<Trip> LinkedTrips(string kind, long id)
    {
        var linked = _db.Trips.Where(t => t.TripStatusId != (long)TripStatusEnum.TripStatus_Canceled);
        return kind switch
        {
            "groomer" => linked.Where(t => t.GroomerReserveId == id),
            "clinic" => linked.Where(t => t.ClinicReserveId == id),
            "coach" => linked.Where(t => t.CoachReserveId == id),
            "school" => linked.Where(t => t.SchoolReserveId == id),
            _ => linked.Where(t => t.PansionReserveId == id)
        };
    }

    private async Task<TripChange> TripAsync(string kind, long id, Destination venue, DateTime? start, DateTime? end, CancellationToken ct)
    {
        var trips = await LinkedTrips(kind, id).AsTracking().Include(t => t.TripOptions).Include(t => t.TripPets).AsSplitQuery().ToListAsync(ct);
        if (trips.Count == 0) return new(null, null, null, "این رزرو سفر پت‌رسان ندارد.", null, () => { });
        var trip = trips[0];
        TripChange Conflict(string text) => new(trip.Id, null, null, $"سفر پت‌رسان شمارهٔ {trip.Id}", text, null);
        if (trips.Count != 1 || trip.DriverId.HasValue || trip.TripStatusId != (long)TripStatusEnum.TripStatus_Requested ||
            trip.ProgressStageId > 0 || trip.SecondDestination != null || trip.IsReturnLeg || trip.PetResanServiceScheduleId.HasValue)
            return Conflict("سفر پت‌رسان به هماهنگی عملیاتی نیاز دارد. پیش از انتقال وضعیت سفر و راننده را تعیین تکلیف کنید.");
        var departure = start?.AddMinutes(-(trip.ScheduledLeadMinutes ?? 60));
        if (!departure.HasValue || departure <= DateTime.Now || venue.Location == null || trip.Origin == null)
            return Conflict("زمان حرکت یا مختصات مقصد پت‌رسان برای انتقال معتبر نیست.");
        var hoursError = PetResanBookingHours.VenueDepartureError<TripDto>(departure.Value, trip.RoundTrip && trip.PlatformFunded ? end : null);
        if (hoursError != null)
            return Conflict(hoursError.Messages[0].Item1);
        var origin = new PointDto(trip.Origin.X, trip.Origin.Y);
        var destination = new PointDto(venue.Location.X, venue.Location.Y);
        var coverageError = await PetResanCoverage.GetErrorAsync<TripDto>(_db, origin, destination);
        if (coverageError != null)
            return Conflict(coverageError.Messages[0].Item1);

        if (!trip.IsPaid && (trip.FromWallet || trip.RebateId.HasValue ||
            await Application.Services.Order.PaymentSrv.PaymentAttemptRules.HasLiveAttemptAsync(_db, "Trip", trip.Id.ToString(CultureInfo.InvariantCulture))))
            return Conflict("پرداخت یا تخفیف سفر در انتظار تعیین تکلیف است.");
        var fare = trip.Price;
        if (!trip.IsPaid)
        {
            fare = await _tripPricing.CalculateTripPrice(new TripDto
            {
                Origin = origin, Destination = destination,
                FromAddress = trip.FromAddress, ToAddress = venue.Address, TripStartDateTime = departure, RoundTrip = trip.RoundTrip,
                TripStopId = trip.TripStopId, StopMinutes = trip.StopMinutes, VehicleTypeId = trip.VehicleTypeId,
                TripOptionIds = trip.TripOptions.Select(x => x.Id).ToList(), UserPetId = trip.UserPetId,
                UserPetIds = trip.TripPets.Select(x => x.UserPetId).ToList()
            });
            if (!double.IsFinite(fare) || fare <= 0) return Conflict("محاسبهٔ تعرفهٔ سفر برای مقصد تازه ممکن نیست.");
        }
        var fareText = (trip.IsPaid ? trip.PaymentPrice : fare).ToString("N0", CultureInfo.GetCultureInfo("fa-IR"));
        var amount = trip.IsPaid ? $"کرایهٔ پرداخت‌شده {fareText} تومان حفظ می‌شود" : $"کرایهٔ سفر {fareText} تومان خواهد بود";
        var description = $"مقصد سفر {trip.Id} به {venue.Name} تغییر می‌کند. حرکت {Application.Services.ReserveRescheduleSrv.ReservationTimeChanges.DisplayTime(departure.Value)}، {amount}.";
        return new(trip.Id, departure, fare, description, null, () =>
        {
            trip.Destination = venue.Location;
            trip.ToAddress = venue.Address;
            trip.ScheduledDepartureAt = departure;
            trip.TripStartDateTime = departure;
            trip.ScheduledDispatched = false;
            trip.DriverReminderSentDate = null;
            trip.RouteLength = 0;
            if (!trip.IsPaid) trip.PaymentPrice = trip.Price = fare;
        });
    }
}
