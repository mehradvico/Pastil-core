using Application.Services.PansionSrvs.PansionReserveSrv;
using Application.Common.Enumerable.Code;
using Entities.Entities.PansionField;
using System;
using Xunit;

namespace Application.Tests.PreLaunchFixes;

public class PansionReserveRulesTests
{
    [Theory]
    [InlineData(true, true, true, null, null, true)]
    [InlineData(true, true, true, "condition", true, true)]
    [InlineData(true, true, true, "condition", false, true)]
    [InlineData(false, true, true, null, null, false)]
    [InlineData(false, true, true, "condition", null, false)]
    [InlineData(true, false, false, "condition", false, false)]
    [InlineData(false, true, false, "condition", null, true)]
    [InlineData(false, true, false, "condition", false, false)]
    [InlineData(false, false, true, "condition", null, false)]
    [InlineData(false, false, true, "condition", true, false)]
    public void OvernightAdmissionMatchesAnEnabledService(bool normal, bool infectious, bool therapeutic,
        string? disease, bool? declaredInfectious, bool accepted)
    {
        var profile = new Pansion { OffersNormalBoarding = normal, IsInfectious = infectious, IsNonInfectiousCare = therapeutic };
        Assert.Equal(accepted, PansionReserveRules.ChooseService(profile, false, disease, declaredInfectious, out _) == null);
    }

    [Theory]
    [InlineData(true, null, null, PansionServiceKind.Daycare, 80)]
    [InlineData(false, null, null, PansionServiceKind.Normal, 150)]
    [InlineData(false, "condition", true, PansionServiceKind.Infectious, 240)]
    [InlineData(false, "condition", false, PansionServiceKind.Therapeutic, 350)]
    public void CombinedProfile_UsesOnlyTheRateForTheBookedService(bool hourly, string? disease, bool? declared,
        PansionServiceKind expected, int price)
    {
        var profile = new Pansion
        {
            IsDaycare = null, IsInfectious = true, IsNonInfectiousCare = true, OffersNormalBoarding = true,
            SchoolPrice = 80, PansionPrice = 100, InfectiousPrice = 240, TherapeuticPrice = 350
        };
        var rate = new PansionPet { PansionPrice = 150 };
        Assert.Null(PansionReserveRules.ChooseService(profile, hourly, disease, declared, out var service));
        Assert.Equal(expected, service);
        var start = new DateTime(2026, 12, 21);
        var reservation = new PansionReserve
        {
            ServiceKind = service,
            FromDate = hourly ? null : start,
            ToDate = hourly ? null : start.AddDays(1),
            SchoolCreateDate = hourly ? start : null,
            StartTime = hourly ? "09:00" : null,
            EndTime = hourly ? "10:00" : null
        };
        Assert.Equal(PansionReserveRules.RepriceResult.Changed, PansionReserveRules.Reprice(reservation, profile, rate));
        Assert.Equal((double)price, reservation.Price);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, null)]
    [InlineData(true, null)]
    public void AdminCanCancelOpenStayRegardlessOfPayment(bool paid, bool? expectedPaid)
    {
        var stay = new PansionReserve
        {
            IsReserved = paid,
            StatusId = (long)(paid ? PansionReserveStatusEnum.PansionReserveState_Paid : PansionReserveStatusEnum.PansionReserveState_Registered)
        };
        Assert.Null(PansionReserveRules.AdminCancellationError(stay, expectedPaid, "درخواست مشتری"));
    }

    [Fact]
    public void AdminCancellationRejectsStalePaymentStateMissingReasonAndClosedStays()
    {
        var stay = new PansionReserve { IsReserved = true, StatusId = (long)PansionReserveStatusEnum.PansionReserveState_Paid };
        Assert.NotNull(PansionReserveRules.AdminCancellationError(stay, false, "درخواست مشتری"));
        Assert.NotNull(PansionReserveRules.AdminCancellationError(stay, true, "  "));
        stay.DoneDate = DateTime.Now;
        Assert.NotNull(PansionReserveRules.AdminCancellationError(stay, true, "درخواست مشتری"));
        stay.DoneDate = null;
        stay.StatusId = (long)PansionReserveStatusEnum.PansionReserveState_Complete;
        Assert.NotNull(PansionReserveRules.AdminCancellationError(stay, true, "درخواست مشتری"));
    }

    [Fact]
    public void NightCount_CheckInAndNextDay_IsOneNight()
    {
        // ورود ۲۰ مهر، خروج ۲۱ مهر: قبلاً ۲ روز × ۸۰۰٬۰۰۰ حساب می‌شد
        Assert.Equal(1, PansionReserveRules.NightCount(new DateTime(2026, 10, 12), new DateTime(2026, 10, 13)));
        Assert.Equal(0, PansionReserveRules.NightCount(new DateTime(2026, 10, 12), new DateTime(2026, 10, 12, 18, 0, 0)));
    }

    [Fact]
    public void StaysOverlap_CheckoutDayMayBeNextCheckin()
    {
        var a = new DateTime(2026, 10, 12);
        var b = new DateTime(2026, 10, 13);
        var c = new DateTime(2026, 10, 14);

        Assert.False(PansionReserveRules.StaysOverlap(a, b, b, c));
        Assert.True(PansionReserveRules.StaysOverlap(a, c, b, c));
    }

    [Theory]
    [InlineData("08:00", "22:00", "09:00", "11:00", true)]
    [InlineData("08:00", "22:00", "03:00", "05:00", false)]
    [InlineData("8", "22", "07:30", "09:00", false)]
    [InlineData("08:00", "24:00", "21:00", "23:30", true)]
    [InlineData("صبح", "شب", "03:00", "05:00", true)]
    [InlineData("22:00", "06:00", "03:00", "05:00", true)]
    public void WorkingHours(string open, string close, string start, string end, bool expected)
    {
        Assert.Equal(expected, PansionReserveRules.IsWithinWorkingHours(open, close, TimeSpan.Parse(start), TimeSpan.Parse(end)));
    }

    [Fact]
    public void DaycareHours_RoundUp()
    {
        Assert.Equal(2, PansionReserveRules.DaycareHourCount(TimeSpan.FromHours(8), TimeSpan.FromHours(9.5)));
    }

    [Fact]
    public void Reprice_LegacyDayPlusOneReserve_IsFixedToNights_KeepingRebate()
    {
        var pansion = new Pansion { PansionPrice = 800_000 };
        var reserve = new PansionReserve
        {
            FromDate = new DateTime(2026, 10, 12),
            ToDate = new DateTime(2026, 10, 13),
            DayCount = 2,
            Price = 1_600_000,
            RebatePrice = 100_000,
            PaymentPrice = 1_500_000
        };

        Assert.Equal(PansionReserveRules.RepriceResult.Changed, PansionReserveRules.Reprice(reserve, pansion));
        Assert.Equal(1, reserve.DayCount);
        Assert.Equal(800_000, reserve.Price);
        Assert.Equal(700_000, reserve.PaymentPrice);
        Assert.Equal(PansionReserveRules.RepriceResult.Unchanged, PansionReserveRules.Reprice(reserve, pansion));
    }

    [Fact]
    public void Reprice_SameDayStay_IsInvalid()
    {
        var reserve = new PansionReserve { FromDate = new DateTime(2026, 10, 12), ToDate = new DateTime(2026, 10, 12) };
        Assert.Equal(PansionReserveRules.RepriceResult.Invalid, PansionReserveRules.Reprice(reserve, new Pansion { PansionPrice = 1000 }));
    }

    [Fact]
    public void Reprice_Daycare_UsesHourlyPrice()
    {
        var reserve = new PansionReserve { StartTime = "08:00", EndTime = "10:30", Price = 1 };
        Assert.Equal(PansionReserveRules.RepriceResult.Changed, PansionReserveRules.Reprice(reserve, new Pansion { SchoolPrice = 50_000 }));
        Assert.Equal(3, reserve.HourCount);
        Assert.Equal(150_000, reserve.Price);
    }

    private static readonly PansionPet[] DogAndCatRates =
    {
        new() { PetId = 1, PetSize = "Small", PansionPrice = 300, SchoolPrice = 50 },
        new() { PetId = 1, PetSize = "Large", PansionPrice = 500 },
        new() { PetId = 2, PansionPrice = 250 },
    };

    [Theory]
    [InlineData(1, "Small", PansionReserveRules.PetRateMatch.Accepted, 300d)]
    [InlineData(1, "S", PansionReserveRules.PetRateMatch.Accepted, 300d)]
    [InlineData(1, "XS", PansionReserveRules.PetRateMatch.SizeNotAccepted, 0d)]
    [InlineData(1, "large", PansionReserveRules.PetRateMatch.Accepted, 500d)]
    [InlineData(1, "Medium", PansionReserveRules.PetRateMatch.SizeNotAccepted, 0d)]
    [InlineData(1, null, PansionReserveRules.PetRateMatch.SizeNotAccepted, 0d)]
    [InlineData(2, null, PansionReserveRules.PetRateMatch.Accepted, 250d)]
    [InlineData(2, "Large", PansionReserveRules.PetRateMatch.Accepted, 250d)]
    [InlineData(3, "Small", PansionReserveRules.PetRateMatch.PetNotAccepted, 0d)]
    public void MatchPetRate_PrefersExactSize_ThenAllSizes(long petId, string size, PansionReserveRules.PetRateMatch expected, double nightPrice)
    {
        Assert.Equal(expected, PansionReserveRules.MatchPetRate(DogAndCatRates, petId, size, out var rate));
        Assert.Equal(nightPrice, rate?.PansionPrice ?? 0);
    }

    [Fact]
    public void MatchPetRate_EmptyList_AcceptsEveryPetAtBasePrice()
    {
        Assert.Equal(PansionReserveRules.PetRateMatch.Accepted, PansionReserveRules.MatchPetRate(new PansionPet[0], 9, null, out var rate));
        Assert.Null(rate);
    }

    [Theory]
    [InlineData("XL", 500)]
    [InlineData("Giant", 700)]
    [InlineData("L", 200)]
    [InlineData(null, 200)]
    public void NewSizes_ChooseTheirExactRateBeforeTheUnrestrictedRate(string? size, double expected)
    {
        var rates = new PansionPet[] {
            new() { PetId = 1, PetSize = "obsolete", PansionPrice = 100 },
            new() { PetId = 1, PansionPrice = 200 },
            new() { PetId = 1, PetSize = "XL", PansionPrice = 500 },
            new() { PetId = 1, PetSize = "G", PansionPrice = 700 }
        };
        Assert.Equal(PansionReserveRules.PetRateMatch.Accepted, PansionReserveRules.MatchPetRate(rates, 1, size, out var rate));
        Assert.Equal(expected, rate.PansionPrice);
    }

    [Fact]
    public void UnitPrices_RateWins_MissingRateFallsBackToCenterPrice()
    {
        var pansion = new Pansion { PansionPrice = 1000, SchoolPrice = 100 };
        var rate = new PansionPet { PansionPrice = 700 };

        Assert.Equal(700, PansionReserveRules.UnitPrice(pansion, rate, PansionServiceKind.Normal));
        Assert.Equal(100, PansionReserveRules.UnitPrice(pansion, rate, PansionServiceKind.Daycare));
        Assert.Equal(1000, PansionReserveRules.UnitPrice(pansion, null, PansionServiceKind.Normal));
    }

    [Fact]
    public void Reprice_UsesPetRate()
    {
        var reserve = new PansionReserve { FromDate = new DateTime(2026, 10, 12), ToDate = new DateTime(2026, 10, 14), DayCount = 2, Price = 2000 };

        Assert.Equal(PansionReserveRules.RepriceResult.Changed, PansionReserveRules.Reprice(reserve, new Pansion { PansionPrice = 1000 }, new PansionPet { PansionPrice = 700 }));
        Assert.Equal(1400, reserve.Price);
    }
}
