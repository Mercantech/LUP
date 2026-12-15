using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Olc;

internal sealed class OlcTeacherSchedule
{
    internal const int Days = 45;
    private static readonly TimeZoneInfo Denmark = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    private enum Signal { Leave, External, OnSite, Unclear }
    private sealed record Slot(DateTimeOffset Start, DateTimeOffset End, Signal Kind, bool AllDay = false)
    {
        public bool Contains(DateTimeOffset at) => Start <= at && at < End;
    }

    private readonly List<Slot> slots = [];

    public OlcTeacherSchedule(IEnumerable<TeacherCalendarEvent> events, string[] externalLocations,
        HashSet<(string, DateTimeOffset, DateTimeOffset)> work)
    {
        foreach (var item in events)
        {
            if (item.IsCancelled || item.End <= item.Start) continue;
            var kind = Classify(item, externalLocations, work.Contains((item.Id, item.Start, item.End)));
            if (kind == null) continue;

            // Graph's all-day dates are represented as midnight UTC by the shared client.
            // Their date component is a calendar date, not the instant the event begins.
            slots.Add(item.IsAllDay
                ? new(Local(item.Start.Date), Local(item.End.Date), kind.Value, true)
                : new(item.Start, item.End, kind.Value));
        }
    }

    internal (string Status, DateTimeOffset? ReturnsAt) At(DateTimeOffset now)
    {
        var date = TimeZoneInfo.ConvertTime(now, Denmark).Date;
        var regular = Shift(date)?.Contains(now) == true;
        var active = slots.Where(slot => slot.Contains(now)).ToArray();
        // An all-day workplace marker describes where the shift takes place,
        // not an extra 24 hours of work.
        var onDuty = regular || active.Any(s => !s.AllDay && s.Kind is Signal.OnSite or Signal.External);
        var signals = active.Where(s => !s.AllDay || onDuty || s.Kind == Signal.Leave)
            .Select(s => s.Kind).Distinct().ToArray();
        if (signals.Length > 1 || signals.Contains(Signal.Unclear)) return ("Status ukendt", null);
        if (signals.Contains(Signal.External)) return ("Eksternt", null);
        if (signals.Contains(Signal.OnSite) || regular && signals.Length == 0) return ("I huset", null);

        var leave = slots.Where(s => s.Kind == Signal.Leave).OrderBy(s => s.Start).ToArray();
        var shifts = Enumerable.Range(0, Days).Select(i => Shift(date.AddDays(i))).OfType<Slot>()
            .Concat(slots.Where(s => !s.AllDay && s.Kind is Signal.OnSite or Signal.External));
        DateTimeOffset? next = null;
        foreach (var shift in shifts)
        {
            if (shift.End <= now) continue;
            var start = shift.Start < now ? now : shift.Start;
            foreach (var absence in leave)
                if (absence.Contains(start)) start = absence.End;
            if (start > now && start < shift.End && (next == null || start < next)) next = start;
        }
        return ("Fri", next is { } time ? TimeZoneInfo.ConvertTime(time, Denmark) : null);
    }

    private static Slot? Shift(DateTime date)
    {
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return null;
        var start = Local(date.AddHours(8));
        return new(start, start.AddMinutes(date.DayOfWeek == DayOfWeek.Friday ? 210 : 435), Signal.OnSite);
    }

    private static DateTimeOffset Local(DateTime time) =>
        new(time, Denmark.GetUtcOffset(time));

    private static Signal? Classify(TeacherCalendarEvent item, string[] externalLocations, bool linked)
    {
        var absent = string.Equals(item.ShowAs, "oof", StringComparison.OrdinalIgnoreCase);
        if (item.IsPrivate) return absent ? Signal.Unclear : null;

        var subject = item.Subject.Trim().ToLowerInvariant();
        var place = item.Location?.Trim().ToLowerInvariant();
        var leave = StartsWithLabel(subject, "ferie", "fridag", "fri", "afspadsering", "sommerferie",
            "juleferie", "påskeferie", "efterårsferie", "vinterferie");
        var external = StartsWithLabel(subject, "hjemmearbejde", "eksternt", "virksomhedsbesøg")
            || place is "hjemme" or "hjemmearbejde" or "eksternt"
            || string.Equals(item.ShowAs, "workingElsewhere", StringComparison.OrdinalIgnoreCase)
            || externalLocations.Contains(place, StringComparer.OrdinalIgnoreCase);
        var onSite = place != null && StartsWithLabel(place, "mercantec", "olc", "datahouse");
        if ((leave && (external || onSite)) || (external && onSite)) return Signal.Unclear;
        if (leave) return Signal.Leave;
        if (external) return Signal.External;
        if (absent) return Signal.Unclear;
        if (string.Equals(item.ShowAs, "free", StringComparison.OrdinalIgnoreCase)) return null;
        if (onSite || linked || StartsWithLabel(subject, "undervisning", "workshop", "eksamen", "personalemøde"))
            return Signal.OnSite;
        return null;
    }

    private static bool StartsWithLabel(string text, params string[] labels) =>
        labels.Any(label => text.StartsWith(label, StringComparison.Ordinal) &&
            (text.Length == label.Length || text[label.Length] is ' ' or '-' or '–' or ':' or '('));
}
