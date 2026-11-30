namespace Mercantec.Tech.Api.Rlgl;

public sealed record RlglSettings(double Threshold = 30, double Alpha = 0.2, int IntervalMs = 750);
public sealed record RlglControl(string? Light = null, bool Reset = false, RlglSettings? Settings = null, int? CalibratePlayer = null);
public sealed record RlglTelemetry(double? Rssi, double? RawRssi, int Samples, bool Fresh, int? SignalAgeMs, int? MotionRedPhase = null);
public sealed record RlglPlayerView(int Number, double? Rssi, double? RawRssi, bool Fresh, bool Online, int? Place, bool IsOut,
    double GoalRssi, bool Calibrated, int? CalibrationSamples);
public sealed record RlglSnapshot(string Light, int Round, RlglSettings Settings, RlglPlayerView[] Players);
public sealed record RlglDeviceState(string Light, int Round, double Alpha, int IntervalMs, double Threshold, int? Place, bool IsOut, int? RedPhase);

public sealed class RlglGame
{
    private const int PlayerLimit = 32;
    private readonly object _gate = new();
    private readonly Dictionary<string, Player> _players = new(StringComparer.Ordinal);
    private string _light = "idle";
    private int _round = 1;
    private int _redPhase;
    private int _winners;
    private RlglSettings _settings = new();

    private sealed class Player(int number)
    {
        public readonly int Number = number;
        public Guid? Session;
        public DateTimeOffset Seen = DateTimeOffset.MinValue;
        public double? LastRssi;
        public double? LastRawRssi;
        public bool Fresh;
        public bool IsOut;
        public int? Place;
        public readonly Queue<(DateTimeOffset At, double Rssi)> Window = new();
        public DateTimeOffset WindowStart;
        public DateTimeOffset? CalibrationStarted;
        public double? GoalOffset;
    }

    private double GoalRssi(Player player) => Math.Clamp(-_settings.Threshold + (player.GoalOffset ?? 0), -90, -15);

    public bool Control(RlglControl control, DateTimeOffset? at = null)
    {
        if (control.Light is not (null or "idle" or "red" or "green")) return false;
        if (control.Settings is { } settings &&
            (!double.IsFinite(settings.Threshold) || settings.Threshold is < 15 or > 90 ||
             !double.IsFinite(settings.Alpha) || settings.Alpha is < 0.05 or > 1 ||
             settings.IntervalMs is < 500 or > 2000)) return false;

        lock (_gate)
        {
            var now = at ?? DateTimeOffset.UtcNow;
            if (control.CalibratePlayer is int number)
            {
                var player = _players.Values.FirstOrDefault(p => p.Number == number);
                if (control.Light is not null || control.Reset || control.Settings is not null || _light != "idle" ||
                    player?.Session is null || now - player.Seen >= TimeSpan.FromSeconds(5)) return false;
                player.Window.Clear();
                player.WindowStart = now;
                player.CalibrationStarted = now;
                return true;
            }
            if (control.Reset || control.Light is not null && control.Light != _light ||
                control.Settings is not null && control.Settings != _settings)
            {
                foreach (var player in _players.Values)
                {
                    if (control.Reset) player.Window.Clear();
                    player.WindowStart = now;
                    player.CalibrationStarted = null;
                }
            }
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
                    player.IsOut = false;
                    player.LastRssi = player.LastRawRssi = null;
                    player.Fresh = false;
                }
            }
            var nextLight = control.Light ?? _light;
            if (nextLight == "red" && (_light != "red" || control.Reset)) _redPhase++;
            _light = nextLight;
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
            player.Fresh = false;
            player.Window.Clear();
            player.CalibrationStarted = null;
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
            if (_light == "red" && telemetry.MotionRedPhase == _redPhase && player.Place is null)
                player.IsOut = true;

            player.Fresh = false;
            if (telemetry is { Fresh: true, Samples: > 0, SignalAgeMs: >= 0 and < 2000, Rssi: double rssi })
            {
                player.Fresh = true;
                player.LastRawRssi = telemetry.RawRssi ?? player.LastRawRssi;
                var measured = now.AddMilliseconds(-telemetry.SignalAgeMs.Value);
                if (measured >= player.WindowStart)
                    UpdateSignal(player, measured, telemetry.RawRssi ?? rssi, now);
            }

            return DeviceState(player);
        }
    }

    private void UpdateSignal(Player player, DateTimeOffset measured, double rssi, DateTimeOffset now)
    {
        var window = player.Window;
        if (window.Count > 0)
        {
            var previous = window.Last().At;
            if (measured <= previous) return;
            if (player.CalibrationStarted is null && measured - previous > TimeSpan.FromSeconds(5)) window.Clear();
        }
        var maxAge = TimeSpan.FromSeconds(player.CalibrationStarted.HasValue ? 30 : 10);
        while (window.Count > 0 && (window.Count >= 5 || measured - window.Peek().At > maxAge))
            window.Dequeue();
        window.Enqueue((measured, rssi));
        var ordered = window.Select(reading => reading.Rssi).Order().ToArray();
        var median = (ordered[(ordered.Length - 1) / 2] + ordered[ordered.Length / 2]) / 2;
        player.LastRssi = median;

        if (player.CalibrationStarted is { } started)
        {
            if (now - started >= TimeSpan.FromSeconds(30)) player.CalibrationStarted = null;
            else if (window.Count == 5)
            {
                // Allow 2 dB of ordinary drift around the measured finish line.
                player.GoalOffset = median - 2 + _settings.Threshold;
                player.CalibrationStarted = null;
            }
        }

        var goal = GoalRssi(player);
        if (_light == "green" && !player.IsOut && player.Place is null && rssi >= goal &&
            window.Count(reading => reading.At >= player.WindowStart && reading.Rssi >= goal) >= 3)
            player.Place = ++_winners;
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
                int? calibrationSamples = online && player.CalibrationStarted is { } started && now - started < TimeSpan.FromSeconds(30)
                    ? player.Window.Count : null;
                return new RlglPlayerView(player.Number, player.LastRssi, player.LastRawRssi, fresh, online, player.Place, player.IsOut,
                    GoalRssi(player), player.GoalOffset.HasValue, calibrationSamples);
            }).OrderBy(player => player.Place ?? int.MaxValue).ThenBy(player => player.Number).ToArray();

            return new(_light, _round, _settings, players);
        }
    }

    private RlglDeviceState DeviceState(Player player) =>
        new(_light, _round, _settings.Alpha, _settings.IntervalMs, -GoalRssi(player), player.Place, player.IsOut,
            _light == "red" ? _redPhase : null);

    private static bool Valid(double? value) => !value.HasValue || (double.IsFinite(value.Value) && value.Value is >= -127 and < 0);
}
