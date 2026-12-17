namespace Mercantec.Tech.Contracts;

public enum OlcPanel { Schedule, Teachers, Deployments, Next, Timer, Qr, Tip, Quote, Message }

// Coordinates in the wire format start at zero. CSS grid lines start at one.
public sealed record OlcBox(int X, int Y, int W, int H)
{
    public string GridStyle() => $"--x:{X + 1};--y:{Y + 1};--w:{W};--h:{H}";
    public bool Overlaps(OlcBox other) =>
        X < other.X + other.W && X + W > other.X && Y < other.Y + other.H && Y + H > other.Y;

    public int ScheduleCapacity(int count) => Math.Min(count, Math.Max(1, H / 2));
    // Wide cards split into columns. Keep one more line for wrapping on narrow cards.
    private int DeploymentRows(bool commits)
    {
        var columnWidth = W >= 8 ? W / 2 : W;
        return Math.Max(1, commits ? H * 3 / 4 + (columnWidth >= 5 ? 1 : 0) : H);
    }

    public int DeploymentCapacity(int count, bool showCommitMessages) =>
        Math.Min(count, (W >= 8 ? 2 : 1) * DeploymentRows(showCommitMessages));
    public int DeploymentColumns(int pageSize, bool showCommitMessages) =>
        W >= 8 && pageSize > DeploymentRows(showCommitMessages) ? 2 : 1;
}

public sealed record OlcLayout(OlcBox Schedule, OlcBox Teachers, OlcBox Deployments)
{
    private static readonly OlcBox Full = new(0, 0, 12, 12);
    private static readonly OlcPanel[] Panels = Enum.GetValues<OlcPanel>();

    // Older layouts omit these properties. Their inactive boxes must remain valid.
    public OlcBox Next { get; init; } = Full;
    public OlcBox Timer { get; init; } = Full;
    public OlcBox Qr { get; init; } = Full;
    public OlcBox Tip { get; init; } = Full;
    public OlcBox Quote { get; init; } = Full;
    public OlcBox Message { get; init; } = Full;

    public static int MinHeight(OlcPanel panel) => panel switch
    {
        OlcPanel.Message => 2,
        OlcPanel.Teachers => 3,
        _ => 4
    };

    public OlcBox this[OlcPanel panel] => panel switch
    {
        OlcPanel.Schedule => Schedule,
        OlcPanel.Teachers => Teachers,
        OlcPanel.Deployments => Deployments,
        OlcPanel.Next => Next,
        OlcPanel.Timer => Timer,
        OlcPanel.Qr => Qr,
        OlcPanel.Tip => Tip,
        OlcPanel.Quote => Quote,
        OlcPanel.Message => Message,
        _ => throw new ArgumentOutOfRangeException(nameof(panel))
    };

    public OlcLayout With(OlcPanel panel, OlcBox box) => panel switch
    {
        OlcPanel.Schedule => this with { Schedule = box },
        OlcPanel.Teachers => this with { Teachers = box },
        OlcPanel.Deployments => this with { Deployments = box },
        OlcPanel.Next => this with { Next = box },
        OlcPanel.Timer => this with { Timer = box },
        OlcPanel.Qr => this with { Qr = box },
        OlcPanel.Tip => this with { Tip = box },
        OlcPanel.Quote => this with { Quote = box },
        OlcPanel.Message => this with { Message = box },
        _ => throw new ArgumentOutOfRangeException(nameof(panel))
    };

    public bool IsValid(OlcDisplaySettings settings)
    {
        // Validate even hidden boxes. Only visible components have to be disjoint.
        var any = false;
        for (var i = 0; i < Panels.Length; i++)
        {
            var panel = Panels[i];
            var box = this[panel];
            if (box is null || box.W is < 4 or > 12 || box.H < MinHeight(panel) || box.H > 12 ||
                box.X < 0 || box.X > 12 - box.W || box.Y < 0 || box.Y > 12 - box.H) return false;
            if (!settings.Visible(panel)) continue;
            any = true;
            for (var j = 0; j < i; j++)
                if (settings.Visible(Panels[j]) && box.Overlaps(this[Panels[j]])) return false;
        }
        return any;
    }

    public static OlcLayout Resolve(OlcDisplaySettings settings) =>
        settings.Layout is { } layout && layout.IsValid(settings)
            ? layout : Arrange(Panels.Where(settings.Visible).ToArray(), "Automatisk");

    // Keep an existing custom layout when adding text, including old layouts
    // published while the message was a separate banner outside the grid.
    public static OlcDisplaySettings PlaceMessage(OlcDisplaySettings settings)
    {
        if (settings.Layout is not { } layout || !settings.Visible(OlcPanel.Message) || layout.IsValid(settings))
            return settings;
        var others = Panels.Where(p => p != OlcPanel.Message && settings.Visible(p)).ToArray();
        for (var h = 4; h >= MinHeight(OlcPanel.Message); h--)
        for (var y = 0; y <= 12 - h; y++)
        for (var x = 0; x <= 8; x++)
        {
            var box = new OlcBox(x, y, 4, h);
            if (!others.Any(p => box.Overlaps(layout[p])))
                return settings with { Layout = layout with { Message = box } };
        }
        foreach (var panel in others.OrderByDescending(p => layout[p].H - MinHeight(p)))
        {
            var box = layout[panel];
            var height = Math.Min(4, box.H - MinHeight(panel));
            if (height < MinHeight(OlcPanel.Message)) continue;
            var split = layout.With(panel, box with { H = box.H - height });
            return settings with { Layout = split with { Message = new(box.X, box.Y + box.H - height, box.W, height) } };
        }
        return settings with { Layout = null };
    }

    public static OlcLayout Arrange(OlcPanel[] visible, string preset)
    {
        var panels = Panels.Where(p => visible?.Contains(p) == true).ToArray();
        var result = new OlcLayout(Full, Full, Full);
        if (panels.Length < 2) return result;

        if (preset == "Kolonner")
        {
            var columns = Math.Min(3, panels.Length);
            for (var i = 0; i < panels.Length; i++)
            {
                var column = i % columns;
                var rows = 1 + (panels.Length - column - 1) / columns;
                var width = 12 / columns;
                var height = 12 / rows;
                result = result.With(panels[i], new(column * width, i / columns * height, width, height));
            }
            return result;
        }

        // Give the largest slot to the schedule or the selected focus. Keep teachers in the short slot.
        var focus = preset == "Dokploy i fokus" && panels.Contains(OlcPanel.Deployments);
        var order = panels.OrderBy(p => p switch
        {
            OlcPanel.Deployments when focus => 0,
            OlcPanel.Schedule => 1,
            OlcPanel.Deployments => 2,
            OlcPanel.Next => 3,
            OlcPanel.Teachers => 5,
            _ => 4
        }).ToArray();
        var boxes = Slots(order.Length, focus, panels.Contains(OlcPanel.Teachers));
        var mirror = focus || (panels.Length == 2 && panels[0] == OlcPanel.Teachers && panels[1] == OlcPanel.Deployments);
        if (preset == "Spejlvendt") mirror = !mirror;
        for (var i = 0; i < order.Length; i++)
        {
            var box = boxes[i];
            result = result.With(order[i], mirror ? box with { X = 12 - box.X - box.W } : box);
        }
        return result;
    }

    // Templates tile the 12 × 12 grid. All but the optional teachers strip
    // are at least four cells high, including the compact nine-card layout.
    private static OlcBox[] Slots(int count, bool focus, bool teachers)
    {
        var width = focus ? 8 : 7;
        var side = 12 - width;
        var strip = focus ? 4 : teachers ? 3 : 6;
        return count switch
        {
            2 => [new(0, 0, width, 12), new(width, 0, side, 12)],
            3 when focus => [new(0, 0, 8, 12), new(8, 0, 4, 8), new(8, 8, 4, 4)],
            3 => [new(0, 0, width, 12), new(width, strip, side, 12 - strip), new(width, 0, side, strip)],
            4 when teachers && !focus => [new(0, 0, width, 12), new(width, 3, side, 5), new(width, 8, side, 4), new(width, 0, side, 3)],
            4 => [new(0, 0, width, 12), new(width, 4, side, 4), new(width, 8, side, 4), new(width, 0, side, 4)],
            5 => [new(0, 0, 8, 8), new(8, 0, 4, 8), new(0, 8, 4, 4), new(4, 8, 4, 4), new(8, 8, 4, 4)],
            6 when focus => [new(0, 0, 8, 8), new(8, 0, 4, 4), new(8, 4, 4, 4),
                new(0, 8, 4, 4), new(4, 8, 4, 4), new(8, 8, 4, 4)],
            6 => [new(0, 0, 4, 8), new(4, 0, 4, 8), new(8, 0, 4, 8),
                new(0, 8, 4, 4), new(4, 8, 4, 4), new(8, 8, 4, 4)],
            7 when focus => [new(0, 0, 4, 12), new(4, 0, 4, 4), new(8, 0, 4, 4),
                new(4, 4, 4, 4), new(8, 4, 4, 4), new(4, 8, 4, 4), new(8, 8, 4, 4)],
            7 => [new(0, 0, 4, 8), new(4, 0, 8, 4), new(4, 4, 4, 4), new(8, 4, 4, 4),
                new(0, 8, 4, 4), new(4, 8, 4, 4), new(8, 8, 4, 4)],
            8 => [new(0, 0, 4, 8), new(4, 0, 4, 4), new(8, 0, 4, 4),
                new(4, 4, 4, 4), new(8, 4, 4, 4), new(0, 8, 4, 4), new(4, 8, 4, 4), new(8, 8, 4, 4)],
            9 => Enumerable.Range(0, 9).Select(i => new OlcBox(i % 3 * 4, i / 3 * 4, 4, 4)).ToArray(),
            _ => throw new ArgumentOutOfRangeException(nameof(count))
        };
    }
}
