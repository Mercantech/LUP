using System.Text.Json;
using Mercantec.Tech.Api.Arcade;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Tests;

public sealed class LogoStackReplayTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public void ServerMatchesJavaScriptFixturesIncludingZeroTickTopoutGravityAndLevelTwoLogoBonuses()
    {
        using var stream = typeof(LogoStackReplayTests).Assembly.GetManifestResourceStream(
            typeof(LogoStackReplayTests).Assembly.GetManifestResourceNames().Single(name => name.EndsWith(".arcade-stack-replays.json")))!;
        var fixtures = JsonSerializer.Deserialize<Package>(stream, Json)!;
        Assert.Equal(LogoStackReplay.RulesVersion, fixtures.RulesVersion);
        Assert.Equal(3, fixtures.Cases.Length);
        Assert.Contains(fixtures.Cases, row => row.Replay.Steps == 0);
        Assert.Contains(fixtures.Cases, row => row.Replay.Inputs.Count == 0);
        Assert.Contains(fixtures.Cases, row => row.Expected.Level == 2);
        foreach (var fixture in fixtures.Cases)
        {
            Assert.True(LogoStackReplay.TryReplay(fixture.Seed, fixture.Replay, out var actual), fixture.Name);
            Assert.Equal(fixture.Expected, actual);
        }
    }

    [Fact]
    public void ReplaysRejectIncompleteOversizedUnorderedAndImpossibleInputs()
    {
        var rules = LogoStackReplay.RulesVersion;
        ArcadeGameFinish[] invalid =
        [
            new(rules, 0, []),
            new(rules, 1, []),
            new(rules, -1, []),
            new(rules, ArcadeGameReplay.MaxSteps + 1, []),
            new("old-version", 0, Drops(8)),
            new(rules, 0, null!),
            new(rules, 0, Drops(7)),
            new(rules, 0, Drops(9)),
            new(rules, 1, Drops(8)), // terminal input actually occurred at tick zero
            new(rules, 0, [new(-1, "drop")]),
            new(rules, 0, [new(1, "drop")]),
            new(rules, 2, [new(1, "left"), new(0, "right")]),
            new(rules, 0, [new(0, "rotate", 1)]),
            new(rules, 0, [new(0, "teleport")]),
            new(rules, 0, [null!]),
            new(rules, 0, Drops(ArcadeGameReplay.MaxInputs + 1))
        ];
        Assert.All(invalid, request => Assert.False(LogoStackReplay.TryReplay(42, request, out _)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ArcadeGameFinish>(
            "{\"rulesVersion\":\"logo-stack-1\",\"steps\":0,\"inputs\":[],\"score\":99999}", Json));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ArcadeGameFinish>(
            "{\"rulesVersion\":\"logo-stack-1\",\"steps\":0,\"inputs\":[{\"step\":0,\"action\":\"drop\",\"userSub\":\"someone\"}]}", Json));
    }

    private static ArcadeGameInput[] Drops(int count) => Enumerable.Repeat(new ArcadeGameInput(0, "drop"), count).ToArray();
    private sealed record Package(string RulesVersion, Case[] Cases);
    private sealed record Case(string Name, uint Seed, ArcadeGameFinish Replay, ArcadeGameResult Expected);
}
