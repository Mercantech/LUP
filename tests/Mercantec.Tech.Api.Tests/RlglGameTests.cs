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
            Assert.Null(game.Record(id, session, new(-30, -30, 1, true, 0), now.AddSeconds(1))!.Place);
            Assert.Equal(i + 1, game.Record(id, session, new(-29, -29, 1, true, 0), now.AddSeconds(2))!.Place);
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
