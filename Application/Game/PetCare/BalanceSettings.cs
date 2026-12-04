using System;
using System.IO;
using System.Text.Json;
using Application.Game.Minigames;

namespace Application.Game.PetCare;

public sealed record NeedRates(decimal Satiety, decimal Hydration, decimal Hygiene, decimal Affection, decimal Comfort);
public sealed record GrowthRates(decimal CoatGrowth, decimal NailGrowth);
public sealed record HappinessWeights(decimal Satiety, decimal Hydration, decimal Energy,
    decimal Hygiene, decimal Affection, decimal Comfort);
public sealed record SimulationRules(int MaxBackgroundDecayHours, int MaxAwakeRecoveryHours,
    int MaxSleepRecoveryHours, decimal SleepEnergyPerHour, decimal AwakeEnergyPerHour,
    NeedRates DecayPerHour, GrowthRates GrowthPerHour, NeedRates AbsenceFloors,
    int StatMax, HappinessWeights HappinessWeights, string DisplayRounding);

public sealed record BalanceSettings(string BalanceVersion, PetNeeds InitialPet, SimulationRules Simulation,
    ParkBallRules ParkBall)
{
    // Pinned proposal for M1. A production adapter must select the rules pinned to its checkpoint.
    public static BalanceSettings ReadPrototype()
    {
        using var stream = typeof(BalanceSettings).Assembly.GetManifestResourceStream("PastilWorld.PrototypeBalance")
            ?? throw new InvalidDataException("Missing M1 balance document.");
        var result = JsonSerializer.Deserialize<BalanceSettings>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        if (result?.Simulation?.DisplayRounding != "halfUp" || string.IsNullOrWhiteSpace(result.BalanceVersion))
            throw new InvalidDataException("Unsupported M1 balance document.");
        return result;
    }
}
