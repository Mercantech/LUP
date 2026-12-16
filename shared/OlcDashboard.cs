namespace Mercantec.Tech.Contracts;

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
    OlcLayout? Layout = null, int DeploymentCount = 3, bool ShowCommitMessages = true, int ScheduleCount = 6)
{
    public static OlcDisplaySettings Default { get; } = new("local", true, true, true, null, null, 15, 0);

    public bool Visible(OlcPanel panel) => panel switch
    {
        OlcPanel.Schedule => ShowSchedule,
        OlcPanel.Teachers => ShowTeachers,
        OlcPanel.Deployments => ShowDeployments,
        _ => false
    };
}

public sealed record OlcHeartbeat(string Theme, long Revision, int Width, int Height);
public sealed record OlcScreenName(string Name);
public sealed record OlcScreen(Guid Id, string Name, string Theme, long Revision, int Width, int Height,
    DateTimeOffset LastSeen, bool Online);
