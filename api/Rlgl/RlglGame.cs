namespace Mercantec.Tech.Api.Rlgl;

public sealed record RlglSettings(double Threshold = 30, double Alpha = 0.2, int IntervalMs = 750);
public sealed record RlglControl(string? Light = null, bool Reset = false, RlglSettings? Settings = null);
public sealed record RlglTelemetry(double? Rssi, double? RawRssi, int Samples, bool Fresh, int? SignalAgeMs);
public sealed record RlglPlayerView(int Number, double? Rssi, double? RawRssi, bool Fresh, bool Online, int? Place);
public sealed record RlglSnapshot(string Light, int Round, RlglSettings Settings, RlglPlayerView[] Players);
public sealed record RlglDeviceState(string Light, int Round, double Alpha, int IntervalMs, double Threshold, int? Place);

public sealed class RlglGame
{
    private const int PlayerLimit = 32;
    private readonly object _gate = new();
    private readonly Dictionary<string, Player> _players = new(StringComparer.Ordinal);
    private string _light = "idle";
    private int _round = 1;
    private int _winners;
    private RlglSettings _settings = new();

    private sealed class Player(int number)
    {
        public readonly int Number = number;
        public Guid? Session;
        public DateTimeOffset Seen = DateTimeOffset.MinValue;
        public double? Rssi;
        public double? Raw;
        public bool Fresh;
        public int? Place;
    }

    public bool Control(RlglControl control)
    {
        if (control.Light is not (null or "idle" or "red" or "green")) return false;
        if (control.Settings is { } settings &&
            (!double.IsFinite(settings.Threshold) || settings.Threshold is < 15 or > 90 ||
             !double.IsFinite(settings.Alpha) || settings.Alpha is < 0.05 or > 1 ||
             settings.IntervalMs is < 500 or > 2000)) return false;

        lock (_gate)
        {
            if (control.Settings is not null) _settings = control.Settings;
            if (control.Reset)
            {
                _round++;
                _winners = 0;
                foreach (var id in _players.Where(entry => entry.Value.Session is null).Select(entry => entry.Key).ToArray())
                    _players.Remove(id);
                foreach (var player in _players.Values)
                {
                    player.Place = null;
                    player.Rssi = player.Raw = null;
                    player.Fresh = false;
                }
            }
            if (control.Light is not null) _light = control.Light;
            return true;
        }
    }

    public bool JoinDevice(string? id, Guid session)
    {
        if (id is not { Length: 12 } || !id.All(Uri.IsHexDigit)) return false;
        lock (_gate)
        {
            if (!_players.TryGetValue(id, out var player))
            {
                if (_players.Count >= PlayerLimit)
                {
                    var disconnected = _players.Where(entry => entry.Value.Session is null)
                        .OrderBy(entry => entry.Value.Seen).FirstOrDefault();
                    if (disconnected.Key is null) return false;
                    _players.Remove(disconnected.Key);
                }

                var usedNumbers = _players.Values.Select(item => item.Number).ToHashSet();
                var number = Enumerable.Range(1, PlayerLimit).First(candidate => !usedNumbers.Contains(candidate));
                player = new Player(number);
                _players.Add(id, player);
            }

            player.Session = session;
            player.Seen = DateTimeOffset.MinValue;
            player.Rssi = player.Raw = null;
            player.Fresh = false;
            return true;
        }
    }

    public void Disconnect(string id, Guid session)
    {
        lock (_gate)
        {
            if (_players.TryGetValue(id, out var player) && player.Session == session)
                player.Session = null;
        }
    }

    public RlglDeviceState? Record(string id, Guid session, RlglTelemetry telemetry, DateTimeOffset now)
    {
        if (telemetry.Samples is < 0 or > 100 || telemetry.SignalAgeMs is < 0 ||
            !Valid(telemetry.Rssi) || !Valid(telemetry.RawRssi)) return null;

        lock (_gate)
        {
            if (!_players.TryGetValue(id, out var player) || player.Session != session) return null;
            if (now - player.Seen < TimeSpan.FromMilliseconds(200)) return DeviceState(player);

            player.Seen = now;
            player.Rssi = telemetry.SignalAgeMs is >= 0 and < 2000 ? telemetry.Rssi : null;
            player.Raw = telemetry.RawRssi;
            player.Fresh = telemetry.Fresh && telemetry.Samples > 0 && telemetry.SignalAgeMs is >= 0 and < 2000 && player.Rssi.HasValue;
            if (_light == "green" && player.Place is null && player.Fresh &&
                player.Rssi is double rssi && -rssi < _settings.Threshold)
                player.Place = ++_winners;

            return DeviceState(player);
        }
    }

    public RlglSnapshot Snapshot(DateTimeOffset now)
    {
        lock (_gate)
        {
            var players = _players.Values.Select(player =>
            {
                var age = now - player.Seen;
                var online = player.Session.HasValue && age < TimeSpan.FromSeconds(5);
                var fresh = online && player.Fresh && age < TimeSpan.FromSeconds(2);
                return new RlglPlayerView(player.Number, online ? player.Rssi : null, online ? player.Raw : null, fresh, online, player.Place);
            }).OrderBy(player => player.Place ?? int.MaxValue).ThenByDescending(player => player.Rssi ?? -128).ToArray();

            return new(_light, _round, _settings, players);
        }
    }

    private RlglDeviceState DeviceState(Player player) =>
        new(_light, _round, _settings.Alpha, _settings.IntervalMs, _settings.Threshold, player.Place);

    private static bool Valid(double? value) => !value.HasValue || (double.IsFinite(value.Value) && value.Value is >= -127 and < 0);
}
