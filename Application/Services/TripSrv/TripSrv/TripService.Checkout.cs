using Application.Common.Dto.LocationPoint;
using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Services.TripSrv.TripSrv.Dto;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.TripSrv.TripSrv;

public partial class TripService
{
    public async Task<BaseResultDto<TripCheckoutDraft>> PrepareTripCheckoutAsync(TripCheckoutRequest request, long userId)
    {
        if ((request.Booking != null) == request.TripId.HasValue || request.TripId <= 0)
            return new(false, Resource.Notification.InvalidData, null);

        try
        {
            return request.Booking != null
                ? await QuoteTripBookingAsync(request.Booking, request.Extras ?? new(), userId)
                : await QuoteTripExtrasAsync(request.TripId.Value, request.Extras ?? new(), userId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Quoting pet transport checkout for user {UserId} and trip {TripId} failed.", userId, request.TripId);
            return new(false, Resource.Notification.TripPriceCalculationFailed, null);
        }
    }

    private async Task<BaseResultDto<TripCheckoutDraft>> QuoteTripBookingAsync(TripBookingRequest booking, TripExtraSelection extras, long userId)
    {
        booking = booking with
        {
            ScheduledDepartureAt = booking.ScheduledDepartureAt is DateTime departure ? PetResanBookingHours.ToTehran(departure) : null,
            UserPetIds = booking.UserPetIds?.Distinct().ToArray() ?? Array.Empty<long>()
        };
        extras = extras with { TripOptionIds = extras.TripOptionIds?.Distinct().OrderBy(id => id).ToArray() ?? Array.Empty<long>() };
        var now = VenueBookingDates.TehranNow();
        var bookingError = await ValidateCheckoutBookingAsync<TripCheckoutDraft>(booking, extras, userId, now);
        if (bookingError != null)
            return bookingError;

        var dto = PriceInput(booking, extras, now);
        var price = RoundCheckoutPrice(await _priceCalculationService.CalculateTripPrice(dto));
        if (!double.IsFinite(price) || price <= 0)
            return new(false, Resource.Notification.FinalPriceIsNotAvailable, null);

        return new(true, new TripCheckoutDraft(booking, null, null, extras, 0, price, null));
    }

    private async Task<BaseResultDto<TripCheckoutDraft>> QuoteTripExtrasAsync(long tripId, TripExtraSelection selection, long userId)
    {
        var trip = await _context.Trips.AsNoTracking().Include(t => t.TripOptions).Include(t => t.TripPets)
            .FirstOrDefaultAsync(t => t.Id == tripId && t.UserId == userId);
        var tripError = CheckoutTripError<TripCheckoutDraft>(trip);
        if (tripError != null)
            return tripError;

        var current = new TripExtraSelection
        {
            RoundTrip = trip.RoundTrip,
            TripStopId = trip.TripStopId,
            StopMinutes = trip.StopMinutes,
            TripOptionIds = trip.TripOptions.Select(option => option.Id).OrderBy(id => id).ToArray()
        };
        if ((selection.TripStopId.HasValue && current.TripStopId.HasValue && current.TripStopId != selection.TripStopId) ||
            (selection.StopMinutes.HasValue && selection.StopMinutes < (current.StopMinutes ?? 0)))
            return new(false, "در پرداخت تکمیلی فقط می‌توانید خدمات سفر را اضافه کنید.", null);

        var updated = new TripExtraSelection
        {
            RoundTrip = current.RoundTrip || selection.RoundTrip,
            TripStopId = selection.TripStopId ?? current.TripStopId,
            StopMinutes = selection.StopMinutes ?? current.StopMinutes,
            TripOptionIds = current.TripOptionIds.Union(selection.TripOptionIds ?? Array.Empty<long>()).OrderBy(id => id).ToArray()
        };
        if (updated.RoundTrip && !current.RoundTrip && trip.SecondDestination != null)
            return new(false, "برای سفر دارای مقصد دوم امکان افزودن مسیر برگشت وجود ندارد.", null);
        if (current.RoundTrip == updated.RoundTrip && current.TripStopId == updated.TripStopId &&
            (current.StopMinutes ?? 0) == (updated.StopMinutes ?? 0) && current.TripOptionIds.SequenceEqual(updated.TripOptionIds))
            return new(false, "گزینه یا زمان جدیدی برای افزودن به سفر انتخاب نشده است.", null);

        var optionsError = await ValidateCheckoutExtrasAsync<TripCheckoutDraft>(updated, current);
        if (optionsError != null)
            return optionsError;

        var booking = new TripBookingRequest
        {
            Origin = new PointDto(trip.Origin.X, trip.Origin.Y),
            Destination = new PointDto(trip.Destination.X, trip.Destination.Y),
            SecondDestination = trip.SecondDestination == null ? null : new PointDto(trip.SecondDestination.X, trip.SecondDestination.Y),
            ScheduledDepartureAt = trip.TripStartDateTime,
            VehicleTypeId = trip.VehicleTypeId,
            UserPetIds = trip.TripPets.Any() ? trip.TripPets.Select(pet => pet.UserPetId).ToArray()
                : trip.UserPetId.HasValue ? new[] { trip.UserPetId.Value } : Array.Empty<long>()
        };
        var now = VenueBookingDates.TehranNow();
        var delta = await _priceCalculationService.CalculateTripExtrasDifferenceAsync(PriceInput(booking, current, now), PriceInput(booking, updated, now));
        if (delta is not double changePrice || !double.IsFinite(changePrice) || changePrice < 0)
            return new(false, Resource.Notification.FinalPriceIsNotAvailable, null);

        return new(true, new TripCheckoutDraft(null, trip.Id, trip.CheckoutRevision, updated, trip.Price, RoundCheckoutPrice(changePrice), null));
    }

    public async Task<BaseResultDto> ValidateTripCheckoutTargetAsync(TripCheckoutDraft draft, long userId)
    {
        if (draft.Booking != null)
        {
            var error = await ValidateCheckoutBookingAsync<long>(draft.Booking, draft.Extras, userId, VenueBookingDates.TehranNow());
            return (BaseResultDto)error ?? new BaseResultDto(true);
        }

        var trip = await _context.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.Id == draft.TripId && t.UserId == userId);
        var tripError = CheckoutTripError<long>(trip) ?? CheckoutRevisionError(trip, draft);
        return (BaseResultDto)tripError ?? new BaseResultDto(true);
    }

    public async Task<BaseResultDto<long>> ApplyPaidTripCheckoutAsync(Payment payment, TripCheckoutDraft draft)
    {
        var now = VenueBookingDates.TehranNow();
        if (draft.TripId.HasValue)
        {
            var trip = await _context.Trips.AsTracking().Include(t => t.TripOptions)
                .FirstOrDefaultAsync(t => t.Id == draft.TripId && t.UserId == payment.UserId);
            var tripError = CheckoutTripError<long>(trip) ?? CheckoutRevisionError(trip, draft);
            if (tripError != null)
                return tripError;

            var current = new TripExtraSelection
            {
                TripOptionIds = trip.TripOptions.Select(option => option.Id).ToArray(),
                TripStopId = trip.TripStopId,
                StopMinutes = trip.StopMinutes,
                RoundTrip = trip.RoundTrip
            };
            var optionsError = await ValidateCheckoutExtrasAsync<long>(draft.Extras, current);
            if (optionsError != null)
                return optionsError;

            await ApplyCheckoutExtrasAsync(trip, draft.Extras, current.TripOptionIds);
            trip.Price += draft.GrossAmount;
            trip.PaymentPrice += draft.GrossAmount;
            trip.WalletPrice += payment.WalletAmount;
            trip.FromWallet |= payment.WalletAmount > 0;
            trip.CheckoutRevision++;
            await _context.SaveChangesAsync();
            return new(true, trip.Id);
        }

        var booking = draft.Booking;
        // The lead time was validated when checkout started. Bank processing must not invalidate it.
        var bookingError = await ValidateCheckoutBookingAsync<long>(booking, draft.Extras, payment.UserId, now, paymentStarted: true);
        if (bookingError != null)
            return bookingError;

        var created = new Trip
        {
            Origin = CheckoutPoint(booking.Origin),
            Destination = CheckoutPoint(booking.Destination),
            SecondDestination = CheckoutPoint(booking.SecondDestination),
            FromAddress = booking.FromAddress,
            ToAddress = booking.ToAddress,
            UserDetail = booking.UserDetail,
            OwnerRidesAlong = booking.OwnerRidesAlong,
            VehicleTypeId = booking.VehicleTypeId,
            IsOnline = true,
            IsPaid = true,
            CreateDate = now,
            TripStartDateTime = booking.ScheduledDepartureAt ?? now,
            ScheduledDepartureAt = booking.ScheduledDepartureAt,
            UserId = payment.UserId,
            TripStatusId = (long)TripStatusEnum.TripStatus_Requested,
            DriverStatusId = (long)DriverStatusEnum.DriverStatus_Requested,
            Price = draft.GrossAmount,
            PaymentPrice = draft.GrossAmount - payment.RebateAmount,
            RebateId = payment.RebateId,
            RebatePrice = payment.RebateAmount,
            FromWallet = payment.WalletAmount > 0,
            WalletPrice = payment.WalletAmount
        };

        ApplyTripPets(created, booking.UserPetIds.ToList(), null);
        await ApplyCheckoutExtrasAsync(created, draft.Extras, Array.Empty<long>());
        await _context.Trips.AddAsync(created);
        await _context.SaveChangesAsync();

        if (payment.RebateId.HasValue)
        {
            created.UserPet = await _context.UserPets.FindAsync(created.UserPetId.Value);
            created.Rebate = await _context.Rebate.FindAsync(payment.RebateId.Value);
            _rebateService.IncreaseUseCount(created);
        }
        if (booking.PreviousTripId.HasValue)
            await CarryForwardDriverExclusionsAsync(booking.PreviousTripId.Value, created.Id, created.UserId);

        return new(true, created.Id);
    }

    public async Task AnnouncePaidTripCheckoutAsync(long tripId)
    {
        var trip = await _context.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tripId && t.IsPaid &&
            t.TripStatusId == (long)TripStatusEnum.TripStatus_Requested);
        if (trip != null)
            await AnnounceLinkedTripAsync(trip);
    }

    private async Task<BaseResultDto<T>> ValidateCheckoutBookingAsync<T>(TripBookingRequest booking, TripExtraSelection extras,
        long userId, DateTime now, bool paymentStarted = false)
    {
        var hoursError = PetResanBookingHours.BookingError<T>(now, booking.ScheduledDepartureAt);
        if (hoursError != null)
            return hoursError;
        if (booking.ScheduledDepartureAt is DateTime departure)
        {
            if (departure <= now)
                return new(false, Resource.Notification.ProviderReserveCannotSelectPastTime, data: default);
            if (!paymentStarted && departure < now.AddHours(3))
                return new(false, "زمان حرکت پت‌رسان باید حداقل ۳ ساعت بعد باشد. زمان دیگری انتخاب کنید.", data: default);
        }

        if (extras.RoundTrip && booking.SecondDestination != null)
            return new(false, "مقصد دوم و مسیر برگشت را نمی‌توان هم‌زمان انتخاب کرد.", data: default);
        var coverageError = await PetResanCoverage.GetErrorAsync<T>(_context, booking.Origin, booking.Destination, booking.SecondDestination);
        if (coverageError != null)
            return coverageError;
        if (await _context.Trips.AnyAsync(TripCurrentForUser(userId, now)))
            return new(false, Resource.Notification.YouAlreadyHaveOnlineTrip, data: default);

        var pets = booking.UserPetIds;
        if (pets.Length == 0 || await _context.UserPets.CountAsync(pet => pets.Contains(pet.Id) && pet.UserId == userId && !pet.Deleted) != pets.Length)
            return new(false, "حداقل یک پت متعلق به حساب خود انتخاب کنید.", data: default);
        if (booking.VehicleTypeId.HasValue && !await _context.Codes.AnyAsync(code => code.Id == booking.VehicleTypeId &&
            code.Active && code.CodeGroup.Label == "VehicleType"))
            return new(false, "نوع خودرو انتخاب‌شده در دسترس نیست.", data: default);

        return await ValidateCheckoutExtrasAsync<T>(extras, new TripExtraSelection { TripOptionIds = Array.Empty<long>() });
    }

    private async Task<BaseResultDto<T>> ValidateCheckoutExtrasAsync<T>(TripExtraSelection extras, TripExtraSelection current)
    {
        var addedOptions = extras.TripOptionIds.Except(current.TripOptionIds).ToArray();
        if (addedOptions.Length > 0 && await _context.TripOptions.CountAsync(option => addedOptions.Contains(option.Id) &&
            option.Active && !option.Deleted && option.Price >= 0) != addedOptions.Length)
            return new(false, "یک یا چند گزینهٔ انتخاب‌شدهٔ پت‌رسان در دسترس نیست.", data: default);
        if (extras.TripStopId.HasValue && extras.TripStopId != current.TripStopId &&
            !await _context.TripStops.AnyAsync(stop => stop.Id == extras.TripStopId && stop.Active && !stop.Deleted && stop.Price >= 0))
            return new(false, "گزینهٔ توقف انتخاب‌شده در دسترس نیست.", data: default);

        return null;
    }

    private static BaseResultDto<long> CheckoutRevisionError(Trip trip, TripCheckoutDraft draft) =>
        trip.CheckoutRevision == draft.TripRevision && trip.Price == draft.CurrentTripPrice
            ? null : new(false, "اطلاعات سفر عوض شده است. هزینهٔ تغییرات را دوباره دریافت کنید.", 0L, 4606);

    private static BaseResultDto<T> CheckoutTripError<T>(Trip trip)
    {
        if (trip == null)
            return new(false, Resource.Notification.NothingFound, data: default);
        if (!trip.IsPaid || trip.PaidWithReserve || trip.PetResanServiceScheduleId.HasValue || trip.ClinicReserveId.HasValue ||
            trip.CoachReserveId.HasValue || trip.GroomerReserveId.HasValue || trip.PansionReserveId.HasValue || trip.SchoolReserveId.HasValue ||
            trip.ProgressStageId >= (int)TripProgressStageEnum.ArrivedDestination ||
            (trip.IsReturnLeg && trip.ProgressStageId >= (int)TripProgressStageEnum.PetPickedUp) ||
            (trip.TripStatusId != (long)TripStatusEnum.TripStatus_Requested && trip.TripStatusId != (long)TripStatusEnum.TripStatus_Accepted))
            return new(false, "در مرحلهٔ فعلی این سفر امکان افزودن خدمات وجود ندارد.", data: default);

        return null;
    }

    private async Task ApplyCheckoutExtrasAsync(Trip trip, TripExtraSelection extras, long[] existingOptionIds)
    {
        trip.RoundTrip = extras.RoundTrip;
        trip.TripStopId = extras.TripStopId;
        trip.StopMinutes = extras.StopMinutes;
        var addedIds = extras.TripOptionIds.Except(existingOptionIds).ToArray();
        if (addedIds.Length == 0)
            return;

        trip.TripOptions ??= new System.Collections.Generic.List<TripOption>();
        var options = await _context.TripOptions.AsTracking().Where(option => addedIds.Contains(option.Id)).ToListAsync();
        foreach (var option in options)
            trip.TripOptions.Add(option);
    }

    private static TripDto PriceInput(TripBookingRequest booking, TripExtraSelection extras, DateTime now) => new()
    {
        Origin = booking.Origin,
        Destination = booking.Destination,
        SecondDestination = booking.SecondDestination,
        TripStartDateTime = booking.ScheduledDepartureAt ?? now,
        UserPetIds = booking.UserPetIds.ToList(),
        VehicleTypeId = booking.VehicleTypeId,
        RoundTrip = extras.RoundTrip,
        TripOptionIds = extras.TripOptionIds.ToList(),
        TripStopId = extras.TripStopId,
        StopMinutes = extras.StopMinutes
    };

    private static Point CheckoutPoint(PointDto point) => point == null ? null : new Point(point.x, point.y) { SRID = 4326 };

    private static double RoundCheckoutPrice(double amount) => Math.Round(amount, MidpointRounding.AwayFromZero);
}
