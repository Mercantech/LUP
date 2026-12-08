using System.Text.Json;
using Mercantec.Tech.Api.Arcade;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Tests;

public sealed class BirthdayCakeReplayTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public void ServerMatchesJavaScriptForZeroTickDropsPerfectCombosReflectionsAndNarrowLayers()
    {
        using var stream = typeof(BirthdayCakeReplayTests).Assembly.GetManifestResourceStream(
            typeof(BirthdayCakeReplayTests).Assembly.GetManifestResourceNames().Single(name => name.EndsWith(".arcade-cake-replays.json")))!;
        var fixtures = JsonSerializer.Deserialize<Package>(stream, Json)!;
        Assert.Equal(BirthdayCakeReplay.RulesVersion, fixtures.RulesVersion);
        Assert.Equal(5, fixtures.Cases.Length);
        Assert.Contains(fixtures.Cases, row => row.Seed == 0);
        Assert.Contains(fixtures.Cases, row => row.Seed == uint.MaxValue);
        Assert.Contains(fixtures.Cases, row => row.Replay.Steps == 0);
        Assert.Contains(fixtures.Cases, row => row.Expected.Level > 20);
        foreach (var fixture in fixtures.Cases)
        {
            Assert.True(BirthdayCakeReplay.TryReplay(fixture.Seed, fixture.Replay, out var actual), fixture.Name);
            Assert.Equal(fixture.Expected, actual);
        }
    }

    [Fact]
    public void HighScoringTraceCannotBeReusedWithAnotherChallengesSeed()
    {
        using var stream = typeof(BirthdayCakeReplayTests).Assembly.GetManifestResourceStream(
            typeof(BirthdayCakeReplayTests).Assembly.GetManifestResourceNames().Single(name => name.EndsWith(".arcade-cake-replays.json")))!;
        var fixture = JsonSerializer.Deserialize<Package>(stream, Json)!.Cases.Single(row => row.Expected.Level > 20);
        Assert.True(BirthdayCakeReplay.TryReplay(42, fixture.Replay, out var expected));
        Assert.Equal(fixture.Expected, expected);
        Assert.False(BirthdayCakeReplay.TryReplay(43, fixture.Replay, out _));
    }

    [Fact]
    public void ReplaysRejectIncompleteOversizedUnorderedAndImpossibleInputs()
    {
        var rules = BirthdayCakeReplay.RulesVersion;
        ArcadeGameFinish[] invalid =
        [
            new(rules, 0, []),
            new(rules, 100, []),
            new(rules, 0, [new(0, "drop")]),
            new(rules, 1, Drops(2)), // the miss occurred at tick zero
            new(rules, 0, Drops(3)), // input after terminal miss
            new(rules, -1, []),
            new(rules, ArcadeGameReplay.MaxSteps + 1, []),
            new("old-version", 0, Drops(2)),
            new(rules, 0, null!),
            new(rules, 0, [new(-1, "drop")]),
            new(rules, 0, [new(1, "drop")]),
            new(rules, 2, [new(1, "drop"), new(0, "drop")]),
            new(rules, 0, [new(0, "drop", 70)]),
            new(rules, 0, [new(0, "teleport")]),
            new(rules, 0, [null!]),
            new(rules, 0, Drops(ArcadeGameReplay.MaxInputs + 1))
        ];
        Assert.All(invalid, request => Assert.False(BirthdayCakeReplay.TryReplay(42, request, out _)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ArcadeGameFinish>(
            "{\"rulesVersion\":\"birthday-cake-1\",\"steps\":0,\"inputs\":[],\"score\":99999}", Json));
    }

    private static ArcadeGameInput[] Drops(int count) => Enumerable.Repeat(new ArcadeGameInput(0, "drop"), count).ToArray();
    private sealed record Package(string RulesVersion, Case[] Cases);
    private sealed record Case(string Name, uint Seed, ArcadeGameFinish Replay, ArcadeGameResult Expected);
}
