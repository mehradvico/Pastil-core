using System;
using System.Collections.Generic;

namespace Application.Game.PetCare;

public sealed record PetNeeds(decimal Satiety, decimal Hydration, decimal Energy, decimal Hygiene,
    decimal Affection, decimal Comfort, decimal CoatGrowth, decimal NailGrowth, string HealthStatus);
public enum Activity { Sleep, Service }
public sealed record ActivityPeriod(Activity Kind, DateTimeOffset Start, DateTimeOffset? End);
public sealed record PetSnapshot(DateTimeOffset EvaluatedAtUtc, string BalanceVersion,
    PetNeeds State, IReadOnlyList<ActivityPeriod> Periods);
public sealed record EffectivePetState(DateTimeOffset EvaluatedAtUtc, string BalanceVersion, PetNeeds State, int Happiness);

public static class PetStateEvaluator
{
    // A read returns a projection. Only an accepted command commits a new checkpoint.
    public static EffectivePetState Evaluate(PetSnapshot snapshot, DateTimeOffset serverNow, BalanceSettings balance)
    {
        if (snapshot.BalanceVersion != balance.BalanceVersion)
            throw new InvalidOperationException("Checkpoint under its original rules before changing balance.");
        var rules = balance.Simulation;
        var now = serverNow < snapshot.EvaluatedAtUtc ? snapshot.EvaluatedAtUtc : serverNow.ToUniversalTime();
        var hours = Math.Min(Hours(snapshot.EvaluatedAtUtc, now), rules.MaxBackgroundDecayHours);
        var state = snapshot.State;
        decimal Decay(decimal value, decimal rate, decimal floor) =>
            Math.Clamp(Math.Max(Math.Min(value, floor), value - hours * rate), 0, rules.StatMax);
        decimal Bound(decimal value) => Math.Clamp(value, 0, rules.StatMax);

        var rates = rules.DecayPerHour;
        var floor = rules.AbsenceFloors;
        var effective = state with
        {
            Satiety = Decay(state.Satiety, rates.Satiety, floor.Satiety),
            Hydration = Decay(state.Hydration, rates.Hydration, floor.Hydration),
            Hygiene = Decay(state.Hygiene, rates.Hygiene, floor.Hygiene),
            Affection = Decay(state.Affection, rates.Affection, floor.Affection),
            Comfort = Decay(state.Comfort, rates.Comfort, floor.Comfort),
            Energy = Bound(state.Energy + RecoveredEnergy(snapshot, now, rules)),
            CoatGrowth = Bound(state.CoatGrowth + hours * rules.GrowthPerHour.CoatGrowth),
            NailGrowth = Bound(state.NailGrowth + hours * rules.GrowthPerHour.NailGrowth),
        };
        var w = rules.HappinessWeights;
        var happiness = w.Satiety * effective.Satiety + w.Hydration * effective.Hydration
            + w.Energy * effective.Energy + w.Hygiene * effective.Hygiene
            + w.Affection * effective.Affection + w.Comfort * effective.Comfort;
        return new(now, balance.BalanceVersion, effective, (int)Math.Round(happiness, MidpointRounding.AwayFromZero));
    }

    private static decimal Hours(DateTimeOffset start, DateTimeOffset end) =>
        Math.Max(0L, (end - start).Ticks) / (decimal)TimeSpan.TicksPerHour;

    private static decimal RecoveredEnergy(PetSnapshot snapshot, DateTimeOffset now, SimulationRules rules)
    {
        var awakeHours = Hours(snapshot.EvaluatedAtUtc, now);
        decimal sleepHours = 0;
        DateTimeOffset? previousEnd = null;
        foreach (var period in snapshot.Periods)
        {
            var end = period.End ?? DateTimeOffset.MaxValue;
            if (end <= period.Start || previousEnd > period.Start)
                throw new ArgumentException("Activity periods must be ordered and disjoint.");
            previousEnd = end;
            var from = period.Start > snapshot.EvaluatedAtUtc ? period.Start : snapshot.EvaluatedAtUtc;
            var to = end < now ? end : now;
            if (to <= from) continue;
            awakeHours -= Hours(from, to);
            if (period.Kind == Activity.Sleep)
            {
                var used = Hours(period.Start, from);
                sleepHours += Math.Min(Hours(from, to), Math.Max(0, rules.MaxSleepRecoveryHours - used));
            }
        }
        return Math.Min(awakeHours, rules.MaxAwakeRecoveryHours) * rules.AwakeEnergyPerHour
            + sleepHours * rules.SleepEnergyPerHour;
    }
}
