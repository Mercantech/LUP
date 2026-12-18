namespace Mercantec.Tech.Contracts;

public sealed class OlcDashboardSession
{
    public required string Ticket { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
}

// Only display fields may cross the boundary to a code-authorized screen.
public sealed record OlcDashboard(DateTimeOffset Now, OlcSource<OlcDay> Schedule,
    OlcSource<OlcTeacher> Kasper, OlcSource<OlcTeacher> Mathias, OlcSource<OlcDeployment[]> Deployments);

public sealed record OlcSource<T>(T? Data, DateTimeOffset? UpdatedAt, bool Stale) where T : class
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);
    public bool Expired(DateTimeOffset now) => Data is null || UpdatedAt is null || now - UpdatedAt >= MaxAge;
}

public sealed record OlcDay(DateOnly Date, OlcClass[] Classes, OlcUpcoming[]? Later = null);
public sealed record OlcUpcoming(string ClassName, string Title, DateTimeOffset Start, DateTimeOffset End);
public sealed record OlcClass(string Name, OlcLesson? Current, OlcLesson? Next, OlcLesson? Following = null,
    OlcLesson[]? Lessons = null);
public sealed record OlcLesson(string Title, DateTimeOffset Start, DateTimeOffset End,
    string? Kind = null, string? AttendanceMode = null);
public sealed record OlcTeacher(string Name, string? AvatarId, string Status, DateTimeOffset? ReturnsAt);
public sealed record OlcDeployment(string Service, string Title, string Status,
    DateTimeOffset? CreatedAt, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt);

public sealed record OlcDisplaySettings(string Theme, bool ShowSchedule, bool ShowTeachers, bool ShowDeployments,
    string? Message, DateTimeOffset? MessageUntil, int PageSeconds, long Revision,
    OlcLayout? Layout = null, int DeploymentCount = 3, bool ShowCommitMessages = true, int ScheduleCount = 6,
    OlcExtras? Extras = null, DailyQuoteToday? Quote = null, bool QuoteUnavailable = false)
{
    public static OlcDisplaySettings Default { get; } = new("local", true, true, true, null, null, 15, 0);

    public bool Visible(OlcPanel panel) => panel switch
    {
        OlcPanel.Schedule => ShowSchedule,
        OlcPanel.Teachers => ShowTeachers,
        OlcPanel.Deployments => ShowDeployments,
        OlcPanel.Next => Extras?.ShowNext == true,
        OlcPanel.Timer => Extras?.ShowTimer == true,
        OlcPanel.Qr => Extras?.ShowQr == true,
        OlcPanel.Tip => Extras?.ShowTip == true,
        OlcPanel.Quote => Extras?.ShowQuote == true,
        OlcPanel.Message => !string.IsNullOrWhiteSpace(Message),
        _ => false
    };
}

public sealed record OlcExtras(bool ShowNext = false, bool ShowTimer = false, bool ShowQr = false, bool ShowTip = false,
    string QrTitle = "Åbn LUP", string QrUrl = "https://lup.dk/", string TimerTitle = "Fokus", int TimerMinutes = 25,
    DateTimeOffset? TimerEnd = null, int? PausedSeconds = null, string? TimerAction = null, bool ShowQuote = false,
    int MessageScale = 100, OlcRoomAudio? Audio = null)
{
    public static bool ValidTitle(string? title) => !string.IsNullOrWhiteSpace(title) && title.Length <= 40 &&
        !title.Any(c => char.IsControl(c) || c is '<' or '>');

    public static bool ValidUrl(string? address) => address is { Length: > 0 and <= 300 } &&
        !address.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '<' or '>' or '\\') &&
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Length > 0 && uri.UserInfo.Length == 0;

    public bool IsValid() => Audio?.IsValid() != false && ValidTitle(QrTitle) && ValidUrl(QrUrl) && ValidTitle(TimerTitle) &&
        MessageScale is >= 50 and <= 100 && TimerMinutes is >= 1 and <= 180 && PausedSeconds is null or (>= 1 and <= 10800) &&
        (TimerEnd is null || PausedSeconds is null) &&
        TimerAction is null or "start" or "reset" or "pause" or "resume";
}

// Only public, direct audio links. No embedded credentials or signed query strings.
public sealed record OlcRoomAudio(Guid ScreenId, bool Enabled, int Volume = 20, string? StreamUrl = null)
{
    public const string BuiltIn = "/audio/olc/arbejdsro.mp3";

    public bool IsValid() => ScreenId != Guid.Empty && Volume is >= 1 and <= 100 &&
        (StreamUrl is null || ValidStream(StreamUrl));

    public static bool ValidStream(string? link)
    {
        if (!OlcExtras.ValidUrl(link) || !Uri.TryCreate(link, UriKind.Absolute, out var url)
            || url.HostNameType != UriHostNameType.Dns || !url.IsDefaultPort || url.IsLoopback
            || url.Query.Length != 0 || url.Fragment.Length != 0) return false;
        var host = url.IdnHost.TrimEnd('.');
        return host.Contains('.') && !host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            && !host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            && host != "spotify.com" && !host.EndsWith(".spotify.com", StringComparison.OrdinalIgnoreCase)
            && host != "spotify.link" && !host.EndsWith(".spotify.link", StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record OlcHeartbeat(string Theme, long Revision, int Width, int Height);
public sealed record OlcScreenName(string Name);
public sealed record OlcScreen(Guid Id, string Name, string Theme, long Revision, int Width, int Height,
    DateTimeOffset LastSeen, bool Online);
