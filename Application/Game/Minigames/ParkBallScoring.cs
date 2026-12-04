using System;
using System.Collections.Generic;

namespace Application.Game.Minigames;

public sealed record ParkBallRules(string GameId, string RulesetVersion, string ScoringVersion, int DurationMs,
    int Turns, int TurnIntervalMs, int ResponseWindowMs, int Lanes, int PointsPerHit, int PenaltyPerMiss,
    int ScoreMin, int ScoreMax);
public sealed record ThrowEvent(int Sequence, int TurnIndex, int ElapsedMs, int AimLane);
public sealed record BallResult(int Hits, int Misses, int Score);

public static class ParkBallScoring
{
    // Park–Miller, seed in 1..2147483646. Stable across C# and the mobile client.
    public static int[] CreateLanes(int seed, ParkBallRules rules)
    {
        if (seed <= 0 || seed == int.MaxValue) throw new ArgumentOutOfRangeException(nameof(seed));
        var targets = new int[rules.Turns];
        long state = seed;
        for (int turn = 0; turn < targets.Length; turn++)
        {
            state = state * 16807 % int.MaxValue;
            targets[turn] = (int)(state % rules.Lanes);
        }
        return targets;
    }

    // Pure scoring for completed sessions. Wallet writes and session admission belong to M2.
    public static BallResult Finish(IReadOnlyList<int> targets, IReadOnlyList<ThrowEvent> events,
        int sessionElapsedMs, ParkBallRules rules, int? maxEvents = null)
    {
        if (sessionElapsedMs < rules.DurationMs || targets.Count != rules.Turns)
            throw new ArgumentException("Incomplete session or lane schedule.");
        if (events.Count > (maxEvents ?? 2L * rules.Turns))
            throw new ArgumentException("Session event limit exceeded.");
        var seen = new Dictionary<int, ThrowEvent>();
        var played = new HashSet<int>();
        int hits = 0, lastSequence = -1, lastTime = -1;
        foreach (var input in events)
        {
            if (seen.TryGetValue(input.Sequence, out var previous))
            {
                if (previous != input) throw new ArgumentException("Conflicting replay.");
                continue;
            }
            if (input.Sequence <= lastSequence || input.ElapsedMs < lastTime ||
                input.TurnIndex < 0 || input.TurnIndex >= rules.Turns ||
                input.AimLane < 0 || input.AimLane >= rules.Lanes)
                throw new ArgumentException("Invalid throw or order.");
            var offset = input.ElapsedMs - (long)input.TurnIndex * rules.TurnIntervalMs;
            if (offset < 0 || offset >= rules.ResponseWindowMs) throw new ArgumentException("Outside response window.");
            seen.Add(input.Sequence, input);
            lastSequence = input.Sequence;
            lastTime = input.ElapsedMs;
            if (played.Add(input.TurnIndex) && input.AimLane == targets[input.TurnIndex]) hits++;
        }
        int misses = rules.Turns - hits;
        int score = Math.Clamp(hits * rules.PointsPerHit - misses * rules.PenaltyPerMiss, rules.ScoreMin, rules.ScoreMax);
        return new(hits, misses, score);
    }
}
