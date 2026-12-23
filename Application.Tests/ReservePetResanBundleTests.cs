using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Services.TripSrv.TripSrv;
using Application.Services.TripSrv.TripSrv.Dto;
using Entities.Entities;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace Application.Tests
{
    // پت‌رسانِ همراه رزرو (۲۰۲۶-۱۱-۱۱): یک پرداخت برای رزرو + سفر؛ مبلغ سفر برای مرکز پنهان.
    public class ReservePetResanBundleTests
    {
        [Fact]
        public void Center_sees_no_trip_amounts()
        {
            var trip = new LinkedPetResanTripVDto { TripId = 1, Price = 300_000, PaymentPrice = 250_000, PaidWithReserve = true };
            Assert.Equal(250_000, trip.Payable());
            trip.HideAmounts();
            Assert.True(trip.AmountsHidden);
            Assert.Equal(0, trip.Price);
            Assert.Equal(0, trip.PaymentPrice);
        }

        [Fact]
        public void Payable_falls_back_to_price_when_no_payment_price()
        {
            Assert.Equal(120_000, new LinkedPetResanTripVDto { Price = 120_000 }.Payable());
        }

        [Fact]
        public void Platform_funded_trip_keeps_its_fare_with_zero_customer_payable()
        {
            var trip = new Trip { ClinicReserveId = 1, Price = 300_000, Discount = 300_000, PaymentPrice = 0 };
            var summary = new LinkedPetResanTripVDto { Price = trip.Price, PlatformFunded = trip.PlatformFunded };

            Assert.True(summary.PlatformFunded);
            Assert.Equal(300_000, summary.Price);
            Assert.Equal(0, summary.Payable());
        }

        [Fact]
        public void Checkout_keeps_the_quoted_trip_type_and_fare()
        {
            var earlierSnapshot = JsonSerializer.Serialize(new
            {
                Request = new VenuePetResanRequest(),
                AppointmentAt = new System.DateTime(2026, 12, 7, 12, 0, 0),
                DepartureAt = new System.DateTime(2026, 12, 7, 11, 0, 0),
                UserPetId = 1L,
                Price = 300_000d,
                WalletPrice = 0d,
                PlatformFunded = true
            });
            var earlierCheckout = JsonSerializer.Deserialize<VenuePetResanDraft>(earlierSnapshot);
            var roundTripCheckout = earlierCheckout with { Price = 450_000, RoundTrip = true };
            var restored = JsonSerializer.Deserialize<VenuePetResanDraft>(JsonSerializer.Serialize(roundTripCheckout));

            Assert.False(earlierCheckout.RoundTrip);
            Assert.Equal(earlierSnapshot, JsonSerializer.Serialize(earlierCheckout));
            Assert.True(restored.RoundTrip);
            Assert.Equal(450_000, restored.Price);
            Assert.Equal(0, restored.PayablePrice);
            Assert.Equal(0, restored.WalletPrice);

            var oneWayCheckout = earlierCheckout with { Request = earlierCheckout.Request with { RoundTrip = false } };
            var oneWaySnapshot = JsonSerializer.Serialize(oneWayCheckout);
            var restoredOneWay = JsonSerializer.Deserialize<VenuePetResanDraft>(oneWaySnapshot);

            Assert.Null(earlierCheckout.Request.RoundTrip);
            Assert.Equal(false, restoredOneWay.Request.RoundTrip);
            Assert.False(restoredOneWay.RoundTrip);
            Assert.Equal(300_000, restoredOneWay.Price);
            Assert.Equal(0, restoredOneWay.PayablePrice);
        }

        [Fact]
        public void Funded_checkout_displays_waiting_estimate_and_keeps_base_fare_for_settlement()
        {
            var appointment = new System.DateTime(2026, 12, 24, 11, 0, 0);
            var draft = new VenuePetResanDraft(new VenuePetResanRequest(), appointment, appointment.AddHours(-1), 1,
                945_000, PlatformFunded: true, RoundTrip: true, EstimatedWaitingMinutes: 180, WaitingUnitPrice: 15_000);
            var restored = JsonSerializer.Deserialize<VenuePetResanDraft>(JsonSerializer.Serialize(draft));

            Assert.Equal(945_000d, restored.Price);
            Assert.Equal<double?>(540_000d, restored.EstimatedWaitingPrice);
            Assert.Equal(1_485_000d, restored.EstimatedTripPrice);
            Assert.Equal(0d, restored.PayablePrice);
        }

        [Theory]
        [InlineData(PaymentCallbackTypeEnum.ClinicReserve)]
        [InlineData(PaymentCallbackTypeEnum.GroomerReserve)]
        [InlineData(PaymentCallbackTypeEnum.CoachReserve)]
        [InlineData(PaymentCallbackTypeEnum.PansionReserve)]
        public void Pending_bundled_matches_only_unpaid_requested_trip_of_that_reserve(PaymentCallbackTypeEnum type)
        {
            const long reserveId = 7;
            Trip Make(long id, bool bundled, bool paid, TripStatusEnum status, long linked)
            {
                var t = new Trip { Id = id, PaidWithReserve = bundled, IsPaid = paid, TripStatusId = (long)status };
                switch (type)
                {
                    case PaymentCallbackTypeEnum.ClinicReserve: t.ClinicReserveId = linked; break;
                    case PaymentCallbackTypeEnum.GroomerReserve: t.GroomerReserveId = linked; break;
                    case PaymentCallbackTypeEnum.CoachReserve: t.CoachReserveId = linked; break;
                    default: t.PansionReserveId = linked; break;
                }
                return t;
            }

            var trips = new List<Trip>
            {
                Make(1, true, false, TripStatusEnum.TripStatus_Requested, reserveId),   // ✓
                Make(2, true, true, TripStatusEnum.TripStatus_Requested, reserveId),    // پرداخت‌شده
                Make(3, false, false, TripStatusEnum.TripStatus_Requested, reserveId),  // پرداخت جدا
                Make(4, true, false, TripStatusEnum.TripStatus_Canceled, reserveId),    // لغوشده
                Make(5, true, false, TripStatusEnum.TripStatus_Requested, 99),          // رزرو دیگر
            }.AsQueryable();

            var ids = LinkedPetResanTripHelper.PendingBundled(trips, type, reserveId).Select(t => t.Id).ToList();
            Assert.Equal(new[] { 1L }, ids);
        }

        [Fact]
        public void Other_payment_types_have_no_bundled_trip()
        {
            Assert.Null(LinkedPetResanTripHelper.ReserveMatch(PaymentCallbackTypeEnum.Trip, 1));
        }

        // تا رزرو پرداخت نشده، سفرِ همراه به راننده نمایش داده/سپرده نمی‌شود و jobها سراغش نمی‌روند.
        [Fact]
        public void Unpaid_bundled_trip_is_hidden_from_drivers_and_jobs()
        {
            var source = System.IO.File.ReadAllText(Path.Combine(FindBackendRoot(), "Application", "Services", "TripSrv", "TripSrv", "TripService.cs"));
            var guards = source.Split("(!t.PaidWithReserve || t.IsPaid)").Length - 1;
            Assert.True(guards >= 6, $"expected the unpaid-bundled guard in driver accept/list, dispatch, admin notice and auto-cancel; found {guards}");
            Assert.Contains("if (trip.PaidWithReserve && !trip.IsPaid)", source);
            Assert.Contains("if (!trip.PaidWithReserve)\n                await AnnounceLinkedTripAsync(trip);", source.Replace("\r\n", "\n"));
        }

        private static string FindBackendRoot()
        {
            var dir = new DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(Path.Combine(dir.FullName, "Application", "Application.csproj")))
                dir = dir.Parent;
            return dir?.FullName ?? throw new DirectoryNotFoundException("backend root");
        }
    }
}
