using Application.Game.Minigames;
using Application.Game.PetCare;
using System.Text.Json;
using Xunit;

namespace Application.Tests.Game;

public class ParkBallScoringTests
{
    private static readonly ParkBallRules Rules = BalanceSettings.ReadPrototype().ParkBall;
    private static readonly int[] Targets = ParkBallScoring.CreateLanes(1, Rules);

    [Fact]
    public void MatchesSharedMobileExamples()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Game", "Fixtures", "park_ball.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var fixture = doc.RootElement;
        var targets = ParkBallScoring.CreateLanes(fixture.GetProperty("seed").GetInt32(), Rules);
        Assert.Equal(fixture.GetProperty("rulesetVersion").GetString(), Rules.RulesetVersion);
        Assert.Equal(fixture.GetProperty("targets").Deserialize<int[]>(), targets);
        foreach (var example in fixture.GetProperty("examples").EnumerateArray())
        {
            var events = example.GetProperty("throws").Deserialize<ThrowEvent[]>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            var result = ParkBallScoring.Finish(targets, events, fixture.GetProperty("elapsedMs").GetInt32(), Rules);
            Assert.Equal(example.GetProperty("expectedHits").GetInt32(), result.Hits);
            Assert.Equal(example.GetProperty("expectedScore").GetInt32(), result.Score);
        }
    }

    [Fact]
    public void ReplaysAndSecondAimCannotImproveScore()
    {
        var miss = new ThrowEvent(0, 0, 100, (Targets[0] + 1) % Rules.Lanes);
        var correction = new ThrowEvent(1, 0, 110, Targets[0]);
        Assert.Equal(0, ParkBallScoring.Finish(Targets, [miss, miss, correction], 60000, Rules).Hits);
        Assert.Throws<ArgumentException>(() => ParkBallScoring.Finish(Targets,
            [miss, correction with { Sequence = 0 }], 60000, Rules));
    }

    [Theory]
    [InlineData(0, 0, -1, 0)]
    [InlineData(0, 0, 0, 3)]
    [InlineData(0, 0, 1500, 0)]
    [InlineData(0, 20, 60000, 0)]
    public void RejectsInvalidOrLateEvents(int sequence, int turn, int ms, int lane)
    {
        Assert.Throws<ArgumentException>(() => ParkBallScoring.Finish(Targets,
            [new(sequence, turn, ms, lane)], 60000, Rules));
    }

    [Fact]
    public void TranscriptLimitAppliesEvenToRepeatedTaps()
    {
        var repeated = Enumerable.Repeat(new ThrowEvent(0, 0, 10, Targets[0]), 41).ToArray();
        Assert.Throws<ArgumentException>(() => ParkBallScoring.Finish(Targets, repeated, 60000, Rules));
    }

    [Fact]
    public void RejectsEarlyFinish()
    {
        Assert.Throws<ArgumentException>(() => ParkBallScoring.Finish(Targets, [], 59999, Rules));
    }
}
