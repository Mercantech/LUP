namespace Mercantec.Tech.Contracts;

public enum OlcPanel { Schedule, Teachers, Deployments }

// Coordinates in the wire format start at zero. CSS grid lines start at one.
public sealed record OlcBox(int X, int Y, int W, int H)
{
    public string GridStyle() => $"--x:{X + 1};--y:{Y + 1};--w:{W};--h:{H}";
    public bool Overlaps(OlcBox other) =>
        X < other.X + other.W && X + W > other.X && Y < other.Y + other.H && Y + H > other.Y;

    public int ScheduleCapacity(int count) => Math.Min(count, Math.Max(1, (H - 1) / 2 + (H == 12 ? 1 : 0)));
    public int DeploymentCapacity(int count, bool showCommitMessages) =>
        Math.Min(count, (W >= 8 ? 2 : 1) * Math.Max(1, showCommitMessages ? H / 2 : H - 1));
    public int DeploymentColumns(int pageSize, bool showCommitMessages) =>
        W >= 8 && pageSize > (showCommitMessages ? H / 2 : H - 1) ? 2 : 1;
}

public sealed record OlcLayout(OlcBox Schedule, OlcBox Teachers, OlcBox Deployments)
{
    public static int MinHeight(OlcPanel panel) => panel == OlcPanel.Teachers ? 3 : 4;

    public OlcBox this[OlcPanel panel] => panel switch
    {
        OlcPanel.Schedule => Schedule,
        OlcPanel.Teachers => Teachers,
        OlcPanel.Deployments => Deployments,
        _ => throw new ArgumentOutOfRangeException(nameof(panel))
    };

    public OlcLayout With(OlcPanel panel, OlcBox box) => panel switch
    {
        OlcPanel.Schedule => this with { Schedule = box },
        OlcPanel.Teachers => this with { Teachers = box },
        OlcPanel.Deployments => this with { Deployments = box },
        _ => throw new ArgumentOutOfRangeException(nameof(panel))
    };

    public bool IsValid(OlcDisplaySettings settings)
    {
        // Validate even hidden boxes. Only visible components have to be disjoint.
        foreach (var panel in Enum.GetValues<OlcPanel>())
        {
            var box = this[panel];
            if (box is null || box.W is < 4 or > 12 || box.H < MinHeight(panel) || box.H > 12 ||
                box.X < 0 || box.X > 12 - box.W || box.Y < 0 || box.Y > 12 - box.H) return false;
        }
        return !(settings.ShowSchedule && settings.ShowTeachers && Schedule.Overlaps(Teachers))
            && !(settings.ShowSchedule && settings.ShowDeployments && Schedule.Overlaps(Deployments))
            && !(settings.ShowTeachers && settings.ShowDeployments && Teachers.Overlaps(Deployments));
    }

    // Absent layout keeps the original automatic sizing, including on older displays.
    public static OlcLayout Resolve(OlcDisplaySettings settings)
    {
        if (settings.Layout is { } layout && layout.IsValid(settings)) return layout;
        var full = new OlcBox(0, 0, 12, 12);
        var left = new OlcBox(0, 0, 7, 12);
        var right = new OlcBox(7, 0, 5, 12);
        return (settings.ShowSchedule, settings.ShowTeachers, settings.ShowDeployments) switch
        {
            (true, true, true) => new(left, new(7, 0, 5, 3), new(7, 3, 5, 9)),
            (true, true, false) => new(left, right, full),
            (true, false, true) => new(left, full, right),
            (false, true, true) => new(full, new(0, 0, 5, 12), new(5, 0, 7, 12)),
            _ => new(full, full, full)
        };
    }
}
