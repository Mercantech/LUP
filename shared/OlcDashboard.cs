namespace Mercantec.Tech.Contracts;

// Only display fields may cross the boundary to a code-authorized screen.
public sealed record OlcDashboard(DateTimeOffset Now, OlcSource<OlcDay> Schedule,
    OlcSource<OlcTeacher> Kasper, OlcSource<OlcTeacher> Mathias, OlcSource<OlcDeployment[]> Deployments);

public sealed record OlcSource<T>(T? Data, DateTimeOffset? UpdatedAt, bool Stale) where T : class
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);
    public bool Expired(DateTimeOffset now) => Data is null || UpdatedAt is null || now - UpdatedAt >= MaxAge;
}

public sealed record OlcDay(DateOnly Date, OlcClass[] Classes);
public sealed record OlcClass(string Name, OlcLesson? Current, OlcLesson? Next, OlcLesson? Following = null,
    OlcLesson[]? Lessons = null);
public sealed record OlcLesson(string Title, DateTimeOffset Start, DateTimeOffset End,
    string? Kind = null, string? AttendanceMode = null);
public sealed record OlcTeacher(string Name, string? AvatarId, string Status, DateTimeOffset? ReturnsAt);
public sealed record OlcDeployment(string Service, string Title, string Status,
    DateTimeOffset? CreatedAt, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt);
