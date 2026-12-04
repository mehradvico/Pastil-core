using Application.Game.PetCare;
using Xunit;

namespace Application.Tests.Game;

public class PetStateEvaluatorTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;
    private static readonly BalanceSettings Balance = BalanceSettings.ReadPrototype();
    private static PetSnapshot NewPet() =>
        new(Start, Balance.BalanceVersion, Balance.InitialPet with { Energy = 20 }, []);

    [Theory]
    [InlineData(8, 42)]
    [InlineData(720, 42)]
    [InlineData(-2, 90)]
    public void PassiveDecayUsesServerTimeAndCapsOneAbsence(int hours, int expected)
    {
        var pet = NewPet();
        var result = PetStateEvaluator.Evaluate(pet, Start.AddHours(hours), Balance);
        Assert.Equal((decimal)expected, result.State.Satiety);
        Assert.Equal(hours < 0 ? Start : Start.AddHours(hours), result.EvaluatedAtUtc);
        for (var read = 0; read < 1000; read++)
            Assert.Equal(result, PetStateEvaluator.Evaluate(pet, Start.AddHours(hours), Balance));
    }

    [Theory]
    [InlineData(0, 35)]
    [InlineData(1, 50)]
    [InlineData(3, 80)]
    public void SleepAndAwakeTimeDoNotOverlap(int sleepHours, int expected)
    {
        var pet = NewPet();
        if (sleepHours > 0)
            pet = pet with { Periods = [new(Activity.Sleep, Start, Start.AddHours(sleepHours))] };
        Assert.Equal((decimal)expected, PetStateEvaluator.Evaluate(pet, Start.AddHours(3), Balance).State.Energy);
    }

    [Fact]
    public void TimedServiceReplacesNormalRecoveryAndPreservesHealth()
    {
        var pet = NewPet();
        pet = pet with { State = pet.State with { Satiety = 20, HealthStatus = "Recovering" },
            Periods = [new(Activity.Service, Start.AddHours(1), null)] };
        var result = PetStateEvaluator.Evaluate(pet, Start.AddHours(48), Balance);
        Assert.Equal(25m, result.State.Energy);
        Assert.Equal(20m, result.State.Satiety);
        Assert.Equal("Recovering", result.State.HealthStatus);
        Assert.Equal(36m, result.State.CoatGrowth);
    }

    [Fact]
    public void MaterializationDiscardsOldDebtAndPreservesSleepStart()
    {
        var pet = NewPet() with { Periods = [new(Activity.Sleep, Start, null)] };
        var now = Start.AddHours(720);
        var result = PetStateEvaluator.Evaluate(pet, now, Balance);
        var checkpoint = pet with { State = result.State with { Energy = 20 }, EvaluatedAtUtc = result.EvaluatedAtUtc };
        var later = PetStateEvaluator.Evaluate(checkpoint, now.AddHours(1), Balance);
        Assert.Equal(36m, later.State.Satiety);
        Assert.Equal(20m, later.State.Energy);
        Assert.Equal(Balance.BalanceVersion, later.BalanceVersion);
    }

    [Fact]
    public void KeepsFractionalStateAndRoundsOnlyForDisplay()
    {
        var pet = NewPet() with { State = new PetNeeds(50, 50, 50, 50, 52.5m, 50, 1, 2, "Well") };
        var result = PetStateEvaluator.Evaluate(pet, Start, Balance);
        Assert.Equal(51, result.Happiness);
        Assert.Equal(52.5m, result.State.Affection);
        Assert.Throws<InvalidOperationException>(() => PetStateEvaluator.Evaluate(
            pet with { BalanceVersion = "other" }, Start, Balance));
    }
}
