using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Services.Setting.NoticeSrv;
using Application.Services.Setting.NoticeSrv.Dto;
using Application.Services.TripSrv.TripSrv.Dto;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.TripSrv.TripSrv
{
    public partial class TripService
    {
        private static readonly TripProgressStageEnum[] ProgressOrder =
        {
            TripProgressStageEnum.EnRouteOrigin,
            TripProgressStageEnum.ArrivedOrigin,
            TripProgressStageEnum.PetPickedUp,
            TripProgressStageEnum.ArrivedDestination
        };

        private static readonly Dictionary<string, string> DriverCompletionItems = new(StringComparer.Ordinal)
        {
            ["photoTaken"] = "از پت عکس گرفته شد.",
            ["videoTaken"] = "از پت فیلم گرفته شد.",
            ["petSecuredInCarrier"] = "پت در باکس قرار گرفت."
        };

        public Task<BaseResultDto<TripVDto>> AdvanceTripProgressAsync(
            long tripId, long driverId, TripProgressStageEnum targetStage, TripDriverCompletionDto completion = null) =>
            AdvanceTripProgressCoreAsync(tripId, driverId, targetStage, completion);

        public Task<BaseResultDto<TripVDto>> AdvanceVenueHandoffAsync(
            long tripId, long driverId, TripVenueHandoffAction action, TripDriverCompletionDto completion = null) =>
            AdvanceTripProgressCoreAsync(tripId, driverId, action == TripVenueHandoffAction.PickUp
                ? TripProgressStageEnum.PetPickedUp : TripProgressStageEnum.ArrivedDestination, completion, action);

        private async Task<BaseResultDto<TripVDto>> AdvanceTripProgressCoreAsync(
            long tripId, long driverId, TripProgressStageEnum targetStage, TripDriverCompletionDto completion, TripVenueHandoffAction? action = null)
        {
            var trip = await _context.Trips.AsTracking()
                .Include(t => t.UserPet).ThenInclude(p => p.Pet)
                .FirstOrDefaultAsync(t => t.Id == tripId);

            if (trip == null)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.NothingFound, null);
            if (driverId <= 0 || trip.DriverId != driverId)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.AccessDenied, null);

            var currentStage = (TripProgressStageEnum)trip.ProgressStageId;
            var handoff = TripVenueHandoffVDto.FromTrip(trip);
            if (action.HasValue && handoff == null)
                return new BaseResultDto<TripVDto>(false, "این سفر در فرایند تحویل رفت‌وبرگشت مرکز نیست.", null);

            var retryNotice = action switch
            {
                TripVenueHandoffAction.DropOff when trip.VenueWaitingStartedAt.HasValue => NoticeTypeLabels.TripVenueDropOff,
                TripVenueHandoffAction.PickUp when trip.VenueWaitingEndedAt.HasValue => NoticeTypeLabels.TripVenuePickedUp,
                TripVenueHandoffAction.DeliverToCustomer when trip.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted &&
                    trip.VenueWaitingEndedAt.HasValue && trip.DriverNote != null =>
                    NoticeTypeLabels.TripPetDeliveredToCustomer,
                _ => null
            };
            if (retryNotice != null && trip.TripStatusId != (long)TripStatusEnum.TripStatus_Canceled)
            {
                await NotifyAdminTripProgressAsync(trip, retryNotice, retryNotice != NoticeTypeLabels.TripVenueDropOff);
                return await FindAsyncVDto(trip.Id, includeDriverNote: true);
            }

            if (!action.HasValue && targetStage == TripProgressStageEnum.ArrivedDestination &&
                trip.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted && trip.DriverNote != null)
            {
                await NotifyAdminTripProgressAsync(trip, handoff != null ? NoticeTypeLabels.TripPetDeliveredToCustomer
                    : NoticeTypeLabels.TripArrivedDestination, trip.RoundTrip && trip.IsReturnLeg);
                return await FindAsyncVDto(trip.Id, includeDriverNote: true);
            }

            if (trip.TripStatusId != (long)TripStatusEnum.TripStatus_Accepted)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.TripNotInStatusToChangeStage, null);

            var returnLeg = trip.IsReturnLeg;
            var beginsReturn = targetStage == TripProgressStageEnum.ArrivedDestination && trip.RoundTrip && !returnLeg;
            var picksUpAtVenue = returnLeg && handoff != null && trip.VenueWaitingStartedAt.HasValue &&
                !trip.VenueWaitingEndedAt.HasValue && targetStage == TripProgressStageEnum.PetPickedUp;
            var validTransition = action switch
            {
                TripVenueHandoffAction.DropOff =>
                    currentStage == TripProgressStageEnum.PetPickedUp && beginsReturn,
                TripVenueHandoffAction.PickUp =>
                    picksUpAtVenue && currentStage is TripProgressStageEnum.EnRouteOrigin or TripProgressStageEnum.ArrivedOrigin,
                TripVenueHandoffAction.DeliverToCustomer =>
                    trip.VenueWaitingEndedAt.HasValue && currentStage == TripProgressStageEnum.PetPickedUp,
                null => targetStage != TripProgressStageEnum.EnRouteOrigin &&
                    Array.IndexOf(ProgressOrder, targetStage) == Array.IndexOf(ProgressOrder, currentStage) + 1 &&
                    Array.IndexOf(ProgressOrder, currentStage) >= 0,
                _ => false
            };
            if (!validTransition)
                return new BaseResultDto<TripVDto>(false, Resource.Notification.TripRequestedStageNotInAllowedSequence, null);

            var completesTrip = targetStage == TripProgressStageEnum.ArrivedDestination && !beginsReturn;
            string driverNote = null;
            if (completesTrip)
            {
                var noteError = GetDriverCompletionNote(completion, out driverNote);
                if (noteError != null)
                    return new BaseResultDto<TripVDto>(false, noteError, null, 400);
            }

            var eventTime = DateTimeOffset.UtcNow;
            var now = eventTime.LocalDateTime;
            if (trip.PlatformFunded && trip.RoundTrip && returnLeg && trip.ScheduledDepartureAt > now)
            {
                if (action != TripVenueHandoffAction.PickUp)
                    return new BaseResultDto<TripVDto>(false, "زمان شروع مسیر برگشت هنوز نرسیده است.", null);
                if (await DriverIsInUpcomingBusyWindowAsync(driverId, trip.Id))
                    return new BaseResultDto<TripVDto>(false, "پت‌رسان سفر پذیرفته‌شدهٔ دیگری دارد و فعلاً نمی‌تواند مسیر برگشت را شروع کند.", null);
            }

            trip.ProgressStageId = (int)targetStage;
            trip.ProgressUpdateDate = now;
            if (beginsReturn)
            {
                (trip.Origin, trip.Destination) = (trip.Destination, trip.Origin);
                (trip.FromAddress, trip.ToAddress) = (trip.ToAddress, trip.FromAddress);
                trip.IsReturnLeg = true;
                trip.ProgressStageId = (int)TripProgressStageEnum.EnRouteOrigin;
                if (handoff != null)
                {
                    var plannedDeparture = await VenueReturnDepartureAsync(trip);
                    var returnDeparture = plannedDeparture is DateTime scheduled && scheduled > now ? scheduled : now;
                    trip.ScheduledDepartureAt = returnDeparture;
                    trip.TripStartDateTime = returnDeparture;
                    trip.DriverReminderSentDate = null;
                    trip.VenueWaitingStartedAt = eventTime;
                    trip.VenueWaitingUnitPrice = Math.Max(0, await _priceCalculationService.GetWaitingUnitPriceAsync());
                }
            }

            if (picksUpAtVenue)
            {
                var startedAt = trip.VenueWaitingStartedAt.Value;
                var endedAt = eventTime > startedAt ? eventTime : startedAt;
                var waitingPrice = Math.Ceiling((endedAt - startedAt).TotalMinutes / 5d) * trip.VenueWaitingUnitPrice.GetValueOrDefault();
                trip.VenueWaitingEndedAt = endedAt;
                trip.VenueWaitingPrice = waitingPrice;
                trip.Price += waitingPrice;
                trip.Discount = trip.Price;
                if (trip.ScheduledDepartureAt > now)
                {
                    trip.ScheduledDepartureAt = now;
                    trip.TripStartDateTime = now;
                }
            }

            if (completesTrip)
            {
                trip.DriverNote = driverNote;
                trip.TripStatusId = (long)TripStatusEnum.TripStatus_Compeleted;
                await ApplyDriverCommissionAsync(trip);
            }

            var notice = targetStage switch
            {
                TripProgressStageEnum.ArrivedOrigin => NoticeTypeLabels.TripArrivedOrigin,
                TripProgressStageEnum.PetPickedUp when picksUpAtVenue => NoticeTypeLabels.TripVenuePickedUp,
                TripProgressStageEnum.PetPickedUp => NoticeTypeLabels.TripPetPickedUp,
                TripProgressStageEnum.ArrivedDestination when beginsReturn && handoff != null => NoticeTypeLabels.TripVenueDropOff,
                TripProgressStageEnum.ArrivedDestination when completesTrip && handoff != null => NoticeTypeLabels.TripPetDeliveredToCustomer,
                _ => NoticeTypeLabels.TripArrivedDestination
            };
            var progressEvent = RecordTripProgress(trip.Id, ProgressNoticeKinds[notice], returnLeg && trip.RoundTrip, eventTime);
            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                _context.Entry(progressEvent).State = EntityState.Detached;
                _context.Entry(trip).State = EntityState.Detached;
                return new BaseResultDto<TripVDto>(false, "مرحلهٔ سفر تغییر کرده است. وضعیت سفر را دوباره دریافت کنید.", null, 409);
            }

            await NotifyAdminTripProgressAsync(trip, notice, returnLeg && trip.RoundTrip);

            if (completesTrip && trip.UserRate == 0)
                await SendTripReviewPushAsync(trip);
            else if (!beginsReturn)
                await SendTripProgressPushAsync(targetStage, trip.UserId, trip.UserPet?.Pet?.Name);

            if (trip.PetResanServiceScheduleId.HasValue && completesTrip)
                await CreateNextServiceOccurrenceAsync(trip.Id);
            return await FindAsyncVDto(trip.Id, includeDriverNote: true);
        }

        private async Task SendTripReviewPushAsync(Trip trip)
        {
            try
            {
                await _pushNotificationService.SendPushAsync("PushTripReviewRequested", trip.UserId,
                    token1: trip.Id.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Queueing review push for trip {TripId} failed.", trip.Id);
            }
        }

        private static string GetDriverCompletionNote(TripDriverCompletionDto completion, out string driverNote)
        {
            driverNote = null;
            var items = completion?.CompletedItems ?? Array.Empty<string>();
            var text = completion?.DriverNote?.Trim();
            if (items.Length > DriverCompletionItems.Count ||
                items.Any(item => item == null || !DriverCompletionItems.ContainsKey(item)) ||
                items.Distinct(StringComparer.Ordinal).Count() != items.Length)
                return "موارد انتخابی گزارش پت‌رسان نامعتبر است.";
            if (text?.Length > 1000)
                return "توضیح پایانی پت‌رسان باید حداکثر ۱۰۰۰ نویسه باشد.";
            if (items.Length == 0 && string.IsNullOrEmpty(text))
                return "برای تکمیل سفر، حداقل یک مورد انجام‌شده را تأیید کنید یا توضیح پایانی بنویسید.";

            var lines = DriverCompletionItems.Where(item => items.Contains(item.Key)).Select(item => item.Value);
            driverNote = string.Join("\n", string.IsNullOrEmpty(text) ? lines : lines.Append(text));
            return null;
        }

        private async Task NotifyAdminTripProgressAsync(Trip trip, string label, bool returnLeg)
        {
            try
            {
                var driver = await _context.Drivers.AsNoTracking().Where(d => d.Id == trip.DriverId)
                    .Select(d => new { d.Name, d.OwnerId }).FirstOrDefaultAsync();
                var venue = TripVenueHandoffVDto.GetVenueType(trip) switch
                {
                    "clinic" => "کلینیک",
                    "groomer" => "آرایشگاه",
                    "coach" => "مرکز مربی",
                    _ => "مرکز"
                };
                var result = await _noticeService.CreateAsync(new NoticeCreateDto
                {
                    Label = label,
                    ActorUserId = driver?.OwnerId,
                    ReferenceType = "Trip",
                    ReferenceId = trip.Id,
                    DeduplicationKey = $"{label}:{trip.Id}{(returnLeg ? ":return" : "")}",
                    Metadata = new Dictionary<string, string>
                    {
                        ["driverName"] = string.IsNullOrWhiteSpace(driver?.Name) ? "پت‌رسان" : driver.Name,
                        ["venue"] = venue,
                        ["leg"] = returnLeg ? "برگشت" : "رفت",
                        ["waitingPrice"] = trip.VenueWaitingPrice?.ToString("N0", CultureInfo.InvariantCulture) ?? "۰"
                    }
                });
                if (!result.IsSuccess)
                    _logger.LogWarning("Admin notice {Label} for trip {TripId} was not recorded.", label, trip.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Creating admin notice {Label} for trip {TripId} failed.", label, trip.Id);
            }
        }

        private async Task SendTripProgressPushAsync(TripProgressStageEnum stage, long userId, string petName)
        {
            try
            {
                var pushType = stage switch
                {
                    TripProgressStageEnum.ArrivedOrigin => PushTypeEnum.PushTripArrivedOrigin,
                    TripProgressStageEnum.PetPickedUp => PushTypeEnum.PushTripPetPickedUp,
                    TripProgressStageEnum.ArrivedDestination => PushTypeEnum.PushTripArrivedDestination,
                    _ => (PushTypeEnum?)null
                };

                if (pushType == null)
                    return;

                await _pushNotificationService.SendPushAsync(pushType.Value, userId, token1: petName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Sending trip progress push for stage {Stage} to user {UserId} failed.", stage, userId);
            }
        }

        private async Task<DateTime?> VenueReturnDepartureAsync(Trip trip)
        {
            if (trip.ClinicReserveId is long clinicReserveId)
                return await _context.ClinicReserves.Where(r => r.Id == clinicReserveId)
                    .Select(r => (DateTime?)r.EndDate).FirstOrDefaultAsync();

            if (trip.GroomerReserveId is long groomerReserveId)
                return await _context.GroomerReserves.Where(r => r.Id == groomerReserveId)
                    .Select(r => (DateTime?)r.EndDate).FirstOrDefaultAsync();

            var coachReserve = await _context.CoachReserves.Where(r => r.Id == trip.CoachReserveId)
                .Select(r => new { r.DoDate, r.EndDate, r.StayDays }).FirstOrDefaultAsync();
            if (coachReserve is { StayDays: > 0 } && coachReserve.DoDate.TimeOfDay == TimeSpan.Zero &&
                trip.ScheduledDepartureAt is DateTime outbound && trip.ScheduledLeadMinutes is int leadMinutes)
                return coachReserve.EndDate.Date.Add(outbound.AddMinutes(leadMinutes).TimeOfDay);

            return coachReserve?.EndDate;
        }

    }
}
