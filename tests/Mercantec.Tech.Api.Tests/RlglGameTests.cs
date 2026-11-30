using Mercantec.Tech.Api.Rlgl;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Mercantec.Tech.Api.Tests;

public class RlglGameTests
{
    [Fact]
    public void TenDevicesJoinTheSharedGameAndOnlyFreshGreenMeasurementsWin()
    {
        var game = new RlglGame();
        var now = DateTimeOffset.UtcNow;
        Assert.Empty(game.Snapshot(now).Players);
        Assert.True(game.Control(new("green")));

        for (var i = 0; i < 10; i++)
        {
            var id = i.ToString("X12");
            var session = Guid.NewGuid();
            Assert.True(game.JoinDevice(id, session));
            Assert.Null(game.Record(id, Guid.NewGuid(), new(-20, -20, 1, true, 0), now));
            Assert.Null(game.Record(id, session, new(-29, null, 0, false, 1000), now)!.Place);
            Assert.Null(game.Record(id, session, new(-31, -31, 1, true, 0), now.AddSeconds(1))!.Place);
            Assert.Equal(i + 1, game.Record(id, session, new(-30, -30, 1, true, 0), now.AddSeconds(2))!.Place);
            Assert.Equal(i + 1, game.Record(id, session, new(-70, -70, 1, true, 0), now.AddSeconds(3))!.Place);
        }

        var view = game.Snapshot(now.AddSeconds(3));
        Assert.Equal(10, view.Players.Length);
        Assert.All(view.Players, player => Assert.True(player.Online));
        Assert.True(game.Control(new("red", Reset: true)));
        var next = game.Snapshot(now.AddSeconds(3));
        Assert.Equal(2, next.Round);
        Assert.All(next.Players, player => Assert.Null(player.Place));
    }

    [Fact]
    public void LostSignalAndRedLightDoNotWin()
    {
        var game = new RlglGame();
        const string id = "123456789ABC";
        var session = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        Assert.True(game.JoinDevice(id, session));
        Assert.True(game.Control(new("red")));
        Assert.Null(game.Record(id, session, new(-20, -20, 1, true, 0), now)!.Place);
        Assert.True(game.Control(new("green")));
        Assert.Null(game.Record(id, session, new(-20, -20, 1, true, 3000), now.AddSeconds(1))!.Place);
        Assert.False(Assert.Single(game.Snapshot(now.AddSeconds(10)).Players).Online);
    }

    [Fact]
    public void LastSignalRemainsVisibleDuringDropoutsAndReconnectUntilANewMeasurementOrRound()
    {
        var game = new RlglGame();
        const string id = "123456789ABC";
        var session = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        Assert.True(game.JoinDevice(id, session));
        Assert.NotNull(game.Record(id, session, new(-49, -51, 1, true, 0), now));
        Assert.True(game.Control(new("green")));

        Assert.Null(game.Record(id, session, new(-25, -25, 0, false, 1800), now.AddSeconds(1))!.Place);
        Assert.NotNull(game.Record(id, session, new(null, null, 0, false, null), now.AddSeconds(2)));
        var withoutSignal = Assert.Single(game.Snapshot(now.AddSeconds(2)).Players);
        Assert.True(withoutSignal.Online);
        Assert.False(withoutSignal.Fresh);
        Assert.Equal(-49, withoutSignal.Rssi);
        Assert.Equal(-51, withoutSignal.RawRssi);

        game.Disconnect(id, session);
        var offline = Assert.Single(game.Snapshot(now.AddSeconds(3)).Players);
        Assert.False(offline.Online);
        Assert.Equal(-49, offline.Rssi);

        var reconnect = Guid.NewGuid();
        Assert.True(game.JoinDevice(id, reconnect));
        Assert.Equal(-49, Assert.Single(game.Snapshot(now.AddSeconds(4)).Players).Rssi);
        Assert.NotNull(game.Record(id, reconnect, new(-35, -36, 1, true, 0), now.AddSeconds(4)));
        Assert.Equal(-35, Assert.Single(game.Snapshot(now.AddSeconds(4)).Players).Rssi);
        Assert.True(game.Control(new("idle", Reset: true)));
        Assert.Null(Assert.Single(game.Snapshot(now.AddSeconds(4)).Players).Rssi);
    }

    [Fact]
    public void MovementOnlyEliminatesUnfinishedPlayersInTheCurrentRedPhase()
    {
        var game = new RlglGame();
        const string winnerId = "000000000001", playerId = "000000000002";
        var winner = Guid.NewGuid();
        var player = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var noSignal = new RlglTelemetry(null, null, 0, false, null);
        Assert.True(game.JoinDevice(winnerId, winner));
        Assert.True(game.JoinDevice(playerId, player));
        Assert.True(game.Control(new("green")));
        Assert.Equal(1, game.Record(winnerId, winner, new(-30, -30, 1, true, 0), now)!.Place);

        Assert.True(game.Control(new("red")));
        var firstRed = game.Record(playerId, player, noSignal, now.AddSeconds(1))!;
        Assert.NotNull(firstRed.RedPhase);
        Assert.False(firstRed.IsOut);
        Assert.True(game.Control(new("green")));
        var late = noSignal with { MotionRedPhase = firstRed.RedPhase };
        Assert.False(game.Record(playerId, player, late, now.AddSeconds(2))!.IsOut);

        Assert.True(game.Control(new("red")));
        var newRed = game.Record(playerId, player, late, now.AddSeconds(3))!;
        Assert.NotEqual(firstRed.RedPhase, newRed.RedPhase);
        Assert.False(newRed.IsOut);
        var moved = noSignal with { MotionRedPhase = newRed.RedPhase };
        Assert.True(game.Record(playerId, player, moved, now.AddSeconds(4))!.IsOut);
        Assert.False(game.Record(winnerId, winner, moved, now.AddSeconds(4))!.IsOut);
        Assert.Contains(game.Snapshot(now.AddSeconds(4)).Players, view => view.Number == 2 && view.IsOut);

        Assert.True(game.Control(new("green")));
        var outOnGreen = game.Record(playerId, player, new(-25, -25, 1, true, 0), now.AddSeconds(5))!;
        Assert.True(outOnGreen.IsOut);
        Assert.Null(outOnGreen.Place);
        Assert.True(game.Control(new("idle", Reset: true)));
        Assert.All(game.Snapshot(now.AddSeconds(5)).Players, view => Assert.False(view.IsOut));
    }

    [Fact]
    public void SettingsDoNotChangeTheLightAndReconnectDoesNotNeedANewRound()
    {
        var game = new RlglGame();
        const string id = "123456789ABC";
        var previous = Guid.NewGuid();
        var current = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        Assert.True(game.JoinDevice(id, previous));
        Assert.True(game.Control(new("green")));
        Assert.True(game.Control(new(Settings: new(35))));
        Assert.True(game.JoinDevice(id, current));
        game.Disconnect(id, previous);

        var state = game.Record(id, current, new(-34, -34, 1, true, 0), now)!;
        Assert.Equal("green", state.Light);
        Assert.Equal(1, state.Place);
        Assert.Equal(1, Assert.Single(game.Snapshot(now).Players).Number);

        game.Disconnect(id, current);
        Assert.False(Assert.Single(game.Snapshot(now).Players).Online);
        Assert.True(game.Control(new(Reset: true)));
        Assert.Empty(game.Snapshot(now).Players);
    }

    [Fact]
    public void ADisconnectedDeviceCanMakeSpaceOnAFullTrack()
    {
        var game = new RlglGame();
        var sessions = Enumerable.Range(0, 32).Select(_ => Guid.NewGuid()).ToArray();
        for (var i = 0; i < sessions.Length; i++)
            Assert.True(game.JoinDevice(i.ToString("X12"), sessions[i]));

        Assert.False(game.JoinDevice("000000000020", Guid.NewGuid()));
        game.Disconnect("000000000000", sessions[0]);
        Assert.True(game.JoinDevice("000000000020", Guid.NewGuid()));
        Assert.Equal(32, game.Snapshot(DateTimeOffset.UtcNow).Players.Select(player => player.Number).Distinct().Count());
    }

    [Fact]
    public void TheSameDeviceKeySurvivesNewApiInstances()
    {
        var directory = Directory.CreateTempSubdirectory("lup-rlgl-");
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DataProtection:KeyDirectory"] = directory.FullName
            }).Build();

            var first = new RlglDeviceKey(configuration);
            var second = new RlglDeviceKey(configuration);
            Assert.Equal(48, first.Value.Length);
            Assert.True(second.Matches(first.Value));
            Assert.False(second.Matches("invalid key"));
            Assert.False(second.Matches(new string(first.Value[0] == '0' ? '1' : '0', 48)));
        }
        finally { directory.Delete(recursive: true); }
    }
}
