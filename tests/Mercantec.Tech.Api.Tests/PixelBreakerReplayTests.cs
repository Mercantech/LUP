using System.Text.Json;
using Mercantec.Tech.Api.Arcade;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Tests;

public sealed class PixelBreakerReplayTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public void AuthoritativeReplayMatchesV8FixturesIncludingFiveMinutesThirtyLevelsAllBoostsAndUnsignedSeed()
    {
        var package = Fixtures();
        Assert.Equal(PixelBreakerReplay.RulesVersion, package.RulesVersion);
        Assert.Equal(3, package.Cases.Length);
        var longRun = Assert.Single(package.Cases, fixture => fixture.Name == "seeded-multiwave-with-bonuses");
        Assert.True(longRun.Expected.DurationMs >= 300_000);
        Assert.True(longRun.Expected.Level >= 16); // exercises the 760px/sec speed cap and seven substeps.
        Assert.Equal(["blast", "multi", "wide"], longRun.Expected.Boosts);
        Assert.Equal(3, longRun.Expected.MaxBalls);
        Assert.Contains(package.Cases, fixture => fixture.Seed == uint.MaxValue);
        foreach (var fixture in package.Cases)
        {
            Assert.Equal("gameover", fixture.Expected.Status);
            Assert.True(PixelBreakerReplay.TryReplay(fixture.Seed, fixture.Replay, out var result), fixture.Name);
            Assert.Equal(new ArcadeGameResult(fixture.Expected.Score, fixture.Expected.DurationMs, fixture.Expected.Level), result);
            Assert.Equal((long)fixture.Replay.Steps * 20, result!.DurationMs);
        }
    }

    [Fact]
    public void IncompleteEarlyTerminalAndUnlaunchedRunsCannotBeSubmitted()
    {
        var fixture = Fixtures().Cases[0];
        var shorter = fixture.Replay with { Steps = fixture.Replay.Steps - 1,
            Inputs = fixture.Replay.Inputs.Where(input => input.Step < fixture.Replay.Steps).ToArray() };
        Assert.False(PixelBreakerReplay.TryReplay(fixture.Seed, shorter, out _));
        Assert.False(PixelBreakerReplay.TryReplay(fixture.Seed, fixture.Replay with { Steps = fixture.Replay.Steps + 1 }, out _));
        var noLaunch = fixture.Replay with { Inputs = fixture.Replay.Inputs.Where(input => input.Action != "launch").ToArray() };
        Assert.False(PixelBreakerReplay.TryReplay(fixture.Seed, noLaunch, out _));
        Assert.False(PixelBreakerReplay.TryReplay(fixture.Seed, new(PixelBreakerReplay.RulesVersion, 0, [new(0, "launch")]), out _));
    }

    [Theory]
    [InlineData("launch", 0)]
    [InlineData("paddle", -1)]
    [InlineData("paddle", 6001)]
    [InlineData("paddle", null)]
    [InlineData("axis", -2)]
    [InlineData("axis", 2)]
    [InlineData("axis", null)]
    [InlineData("score", 99999)]
    [InlineData("drop", null)]
    public void InvalidCommandsAndValueRangesAreRejected(string action, int? value)
    {
        var fixture = Fixtures().Cases[0];
        var inputs = fixture.Replay.Inputs.Prepend(new ArcadeGameInput(0, action, value)).ToArray();
        Assert.False(PixelBreakerReplay.TryReplay(fixture.Seed, fixture.Replay with { Inputs = inputs }, out _));
    }

    [Fact]
    public void BoundsOrderingVersionAndNullGuardsRejectMalformedReplayWithoutSimulation()
    {
        var fixture = Fixtures().Cases[0];
        ArcadeGameFinish[] invalid =
        [
            fixture.Replay with { RulesVersion = "old-version" },
            fixture.Replay with { Steps = -1 },
            fixture.Replay with { Steps = PixelBreakerReplay.MaxSteps + 1 },
            fixture.Replay with { Inputs = null! },
            fixture.Replay with { Inputs = [null!] },
            fixture.Replay with { Inputs = [new(-1, "launch")] },
            fixture.Replay with { Inputs = [new(fixture.Replay.Steps + 1, "axis", 0)] },
            fixture.Replay with { Inputs = [new(1, "axis", -1), new(0, "launch")] },
            fixture.Replay with { Inputs = Enumerable.Repeat(new ArcadeGameInput(0, "axis", 0), PixelBreakerReplay.MaxInputs + 1).ToArray() }
        ];
        Assert.All(invalid, replay => Assert.False(PixelBreakerReplay.TryReplay(fixture.Seed, replay, out _)));
        Assert.False(PixelBreakerReplay.TryReplay(0, null!, out _));
    }

    [Fact]
    public void ValidTerminalCleanupAtStepsIsAllowedButCannotForgeClientPointsOrTime()
    {
        var fixture = Fixtures().Cases[0];
        var cleanup = fixture.Replay with { Inputs = fixture.Replay.Inputs.Concat(
            [new ArcadeGameInput(fixture.Replay.Steps, "axis", 0), new(fixture.Replay.Steps, "paddle", 6000)]).ToArray() };
        Assert.True(PixelBreakerReplay.TryReplay(fixture.Seed, cleanup, out var result));
        Assert.Equal(new(fixture.Expected.Score, fixture.Expected.DurationMs, fixture.Expected.Level), result);
        var json = JsonSerializer.Serialize(fixture.Replay, Json);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ArcadeGameFinish>(json[..^1] + ",\"score\":99999}", Json));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ArcadeGameFinish>(json[..^1] + ",\"durationMs\":1}", Json));
    }

    private static Package Fixtures()
    {
        var assembly = typeof(PixelBreakerReplayTests).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith(".arcade-breaker-replays.json", StringComparison.Ordinal)))!;
        return JsonSerializer.Deserialize<Package>(stream, Json)!;
    }
    private sealed record Package(string RulesVersion, Case[] Cases);
    private sealed record Case(string Name, uint Seed, ArcadeGameFinish Replay, Expected Expected);
    private sealed record Expected(int Score, long DurationMs, int Level, string Status, string[] Boosts, int MaxBalls);
}
