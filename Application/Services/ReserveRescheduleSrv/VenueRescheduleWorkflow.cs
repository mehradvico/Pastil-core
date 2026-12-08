using Application.Common.Dto.Result;
using Microsoft.Extensions.Logging;
using Application.Common.Interface;
using System;
using System.Data;
using System.Threading.Tasks;

namespace Application.Services.ReserveRescheduleSrv;

internal sealed record VenueRescheduleBooking(
    long BookerId, DateTime? CurrentStart, bool Active, Func<long, Task<bool>> CanManageAsync,
    Func<DateTime, Task<(string Error, long? SlotId)>> CheckSlotAsync,
    Func<DateTime, long?, DateTime, Task> MoveAsync,
    Func<Task> NotifyMovedAsync)
{
    public Func<DateTime, string, DateTime?> ResolveStart { get; init; } = (date, _) => date;
}

internal sealed record VenueRescheduleMessages(string NotAllowed, string SameTime, string TimeInPast);

internal sealed class VenueRescheduleWorkflow<TDetails>(
    IDataBaseContext context, string kind, TimeSpan minLead, VenueRescheduleMessages messages,
    Func<long, Task<VenueRescheduleBooking>> loadBooking,
    Func<long, long?, long?, Task<BaseResultDto<TDetails>>> findDetails,
    ILogger logger)
{
    private readonly ReservationTimeChanges _changes = new(context);

    public Task<PendingRescheduleDto> PendingAsync(long id, DateTime? currentStart, bool active) =>
        active
            ? _changes.PendingAsync(kind, id, currentStart, minLead)
            : Task.FromResult<PendingRescheduleDto>(null);

    public Task<BaseResultDto<TDetails>> ProposeAsync(long id, DateTime newDoDate, long? ownerUserId, string newStartTime = null)
    {
        if (ownerUserId.GetValueOrDefault() <= 0)
            return Task.FromResult(Fail(Resource.Notification.AccessDenied));
        return WithBookingAsync(id, ownerUserId, null, async (booking, now) =>
        {
            if (!booking.Active || booking.CurrentStart <= now)
                return new Outcome(messages.NotAllowed);
            if (booking.ResolveStart(newDoDate, newStartTime) is not DateTime requested)
                return new Outcome(Resource.Notification.InvalidData);
            var start = new DateTime(requested.Year, requested.Month, requested.Day, requested.Hour, requested.Minute, 0);
            if (start == booking.CurrentStart)
                return new Outcome(messages.SameTime);
            if (start < now + minLead)
                return new Outcome(messages.TimeInPast);
            var slot = await booking.CheckSlotAsync(start);
            if (slot.Error != null)
                return new Outcome(slot.Error);
            await _changes.RecordAsync(kind, id, booking.CurrentStart, start, ownerUserId.Value, booking.BookerId, now, slot.SlotId);
            await context.SaveChangesAsync();
            return new Outcome();
        });
    }

    public Task<BaseResultDto<TDetails>> DecideAsync(long id, long proposalId, long bookerId, bool accept)
    {
        if (bookerId <= 0)
            return Task.FromResult(Fail(Resource.Notification.AccessDenied));
        return WithBookingAsync(id, null, bookerId, async (booking, now) =>
        {
            var change = await _changes.FindAsync(kind, id, proposalId);
            if (change == null)
                return new Outcome(Resource.Notification.NothingFound);
            var decision = accept ? ReservationTimeChanges.Accepted : ReservationTimeChanges.Declined;
            if (change.Status == decision)
                return new Outcome();
            if (change.Status != ReservationTimeChanges.Pending)
                return new Outcome(ReservationTimeChanges.NoLongerPending);
            if (change.CurrentStart != booking.CurrentStart || change.ProposedByUserId is not long proposer || !await booking.CanManageAsync(proposer))
            {
                await _changes.InvalidateAsync(change, ReservationTimeChanges.Superseded, now);
                await context.SaveChangesAsync();
                return new Outcome("این پیشنهاد با وضعیت فعلی رزرو مطابقت ندارد.");
            }
            if (!booking.Active || booking.CurrentStart <= now || change.ProposedStart < now + minLead)
            {
                await _changes.InvalidateAsync(change, ReservationTimeChanges.Expired, now);
                await context.SaveChangesAsync();
                return new Outcome("مهلت پاسخ به این پیشنهاد تمام شده است.");
            }
            if (accept)
            {
                var slot = await booking.CheckSlotAsync(change.ProposedStart);
                if (slot.Error != null)
                {
                    await _changes.InvalidateAsync(change, ReservationTimeChanges.Expired, now);
                    await context.SaveChangesAsync();
                    return new Outcome(slot.Error);
                }
                await booking.MoveAsync(change.ProposedStart, slot.SlotId, now);
            }
            await _changes.RespondAsync(change, accept, now);
            await context.SaveChangesAsync();
            return new Outcome(Moved: accept);
        });
    }

    private sealed record Outcome(string Error = null, bool Moved = false);

    private async Task<BaseResultDto<TDetails>> WithBookingAsync(long id, long? ownerId, long? bookerId,
        Func<VenueRescheduleBooking, DateTime, Task<Outcome>> action)
    {
        try
        {
            VenueRescheduleBooking booking;
            Outcome result;
            await using (var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable))
            {
                await _changes.LockAsync(kind, id);
                booking = await loadBooking(id);
                if (booking == null)
                    return Fail(Resource.Notification.NothingFound);
                if ((ownerId.HasValue && !await booking.CanManageAsync(ownerId.Value)) || (bookerId.HasValue && booking.BookerId != bookerId))
                    return Fail(Resource.Notification.AccessDenied);
                result = await action(booking, DateTime.Now);
                await transaction.CommitAsync();
            }
            if (result.Error != null)
                return Fail(result.Error);
            if (result.Moved)
            {
                try { await booking.NotifyMovedAsync(); }
                catch (Exception ex) { logger.LogError(ex, "Notifying confirmed {Kind} reservation time for {ReserveId} failed.", kind, id); }
            }
            return await findDetails(id, bookerId, ownerId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Changing the time of {Kind} reservation {ReserveId} failed.", kind, id);
            return Fail(Resource.Notification.Unsuccess);
        }
    }

    private static BaseResultDto<TDetails> Fail(string message) => new(false, message, default);
}
