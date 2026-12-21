using Application.Services.TripSrv;
using Xunit;

namespace Application.Tests;

public class PetResanBookingHoursTests
{
    [Theory]
    [InlineData(8, 59, 59, false)]
    [InlineData(9, 0, 0, true)]
    [InlineData(17, 59, 59, true)]
    [InlineData(18, 0, 0, false)]
    [InlineData(23, 0, 0, false)]
    public void InstantBookingAndScheduledDepartureUseTheSameTehranWindow(int hour, int minute, int second, bool allowed)
    {
        var local = new DateTime(2026, 12, 18, hour, minute, second);
        var request = PetResanBookingHours.BookingError<bool>(local, null);
        var departure = PetResanBookingHours.DepartureError<bool>(local, "scheduledDepartureAt");
        Assert.Equal(allowed, PetResanBookingHours.GetStatus(local).IsOpen);
        if (allowed)
        {
            Assert.Null(request);
            Assert.Null(departure);
            return;
        }
        Assert.Equal(4603, request.Code);
        Assert.Equal(4604, departure.Code);
        Assert.Equal("scheduledDepartureAt", Assert.Single(departure.Messages).Item2);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(19)]
    public void ScheduledBookingOutsideBusinessHoursChecksOnlyDepartureHour(int bookingHour)
    {
        var now = new DateTime(2026, 12, 15, bookingHour, 0, 0);
        var tomorrow = now.Date.AddDays(1);

        Assert.Null(PetResanBookingHours.BookingError<bool>(now, tomorrow.AddHours(9)));
        Assert.Null(PetResanBookingHours.BookingError<bool>(now, tomorrow.AddHours(17).AddMinutes(59)));

        var lateDeparture = PetResanBookingHours.BookingError<bool>(now, tomorrow.AddHours(18));
        Assert.Equal(4604, lateDeparture.Code);
        Assert.Equal("scheduledDepartureAt", Assert.Single(lateDeparture.Messages).Item2);
    }

    [Theory]
    [InlineData(5, 29, false, 15)]
    [InlineData(5, 30, true, null)]
    [InlineData(14, 29, true, null)]
    [InlineData(14, 30, false, 16)]
    [InlineData(21, 0, false, 16)]
    public void StatusUsesTehranDayAndNextOpening(int hour, int minute, bool open, int? nextDay)
    {
        var utc = new DateTime(2026, 12, 15, hour, minute, 0, DateTimeKind.Utc);
        var status = PetResanBookingHours.GetStatus(utc);
        Assert.Equal("Asia/Tehran", status.TimeZone);
        Assert.Equal("09:00", status.OpensAt);
        Assert.Equal("18:00", status.ClosesAt);
        Assert.Equal(open, status.IsOpen);
        Assert.Equal(open, PetResanBookingHours.BookingError<bool>(utc, null) == null);
        Assert.Equal(open, PetResanBookingHours.DepartureError<bool>(utc, "tripStartDateTime") == null);
        if (nextDay.HasValue)
            Assert.Equal(new DateTime(2026, 12, nextDay.Value, 9, 0, 0), status.NextOpeningAt);
        else
            Assert.Null(status.NextOpeningAt);
    }

    [Fact]
    public void LinkedTripChecksPickupAndOnlyScheduledReturn()
    {
        var appointment = new DateTime(2026, 12, 16, 10, 0, 0);
        var pickup = appointment.AddMinutes(-60);
        Assert.Null(PetResanBookingHours.VenueDepartureError<bool>(pickup, null));
        Assert.Null(PetResanBookingHours.VenueDepartureError<bool>(pickup, appointment.AddHours(1)));
        var early = PetResanBookingHours.VenueDepartureError<bool>(appointment.AddMinutes(-120), null);
        Assert.Equal("scheduledDepartureAt", Assert.Single(early.Messages).Item2);
        var late = PetResanBookingHours.VenueDepartureError<bool>(pickup, appointment.AddHours(8));
        Assert.Equal("returnDepartureAt", Assert.Single(late.Messages).Item2);
    }

    [Fact]
    public void WeeklyScheduleChecksBothLegsAndKeepsTheOrderingRule()
    {
        Assert.Null(PetResanBookingHours.ScheduleError<bool>("09:00", null, 0));
        Assert.Null(PetResanBookingHours.ScheduleError<bool>("09:00", "17:59", 0));
        var first = PetResanBookingHours.ScheduleError<bool>("08:59", "12:00", 1);
        Assert.Equal("schedules[1].time", Assert.Single(first.Messages).Item2);
        var second = PetResanBookingHours.ScheduleError<bool>("09:00", "18:00", 2);
        Assert.Equal(4604, second.Code);
        Assert.Equal("schedules[2].returnTime", Assert.Single(second.Messages).Item2);
        Assert.Equal(4604, PetResanBookingHours.ScheduleError<bool>("09:00", "08:30", 0).Code);
        Assert.False(PetResanBookingHours.ScheduleError<bool>("10:00", "09:30", 0).IsSuccess);
    }
}
