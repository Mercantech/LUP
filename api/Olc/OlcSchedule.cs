using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Olc;

public sealed class OlcSchedule(AppDbContext db)
{
    private static readonly TimeZoneInfo Denmark = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    public async Task<OlcDay> ReadAsync(DateTimeOffset now, CancellationToken ct)
    {
        var utc = now.ToUniversalTime();
        var today = LocalDate(utc);
        var events = from item in db.HoldCalendarEvents
                     join hold in db.Hold on item.HoldId equals hold.Id
                     where !hold.Archived && item.QuestId == null
                        && (item.Kind == "teaching" || item.Kind == "workshop" || item.Kind == "exam" || item.Kind == "other")
                     select new
                     {
                         item.Id, item.HoldId, hold.Name, item.Title, item.StartUtc, item.EndUtc,
                         item.Kind, item.AttendanceMode
                     };

        // Find the next occupied day without scanning holidays day by day.
        // SQLite is only used in tests and cannot compare DateTimeOffset in SQL.
        var testRows = db.Database.IsNpgsql() ? null : await events.ToArrayAsync(ct);
        var first = testRows is null
            ? await events.Where(e => e.EndUtc > utc).MinAsync(e => (DateTimeOffset?)e.StartUtc, ct)
            : testRows.Where(e => e.EndUtc > utc).Min(e => (DateTimeOffset?)e.StartUtc);
        if (first is null) return new(today, []);

        var date = first.Value > utc ? LocalDate(first.Value) : today;
        var start = MidnightUtc(date);
        var end = MidnightUtc(date.AddDays(1));
        var rows = testRows is null
            ? await events.Where(e => e.StartUtc < end && e.EndUtc > start).ToArrayAsync(ct)
            : testRows.Where(e => e.StartUtc < end && e.EndUtc > start).ToArray();

        var classes = rows.GroupBy(e => new { e.HoldId, e.Name })
            .OrderBy(g => g.Key.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(g => g.Key.HoldId)
            .Select(g =>
            {
                var lessons = g.OrderBy(e => e.StartUtc).ThenBy(e => e.Id)
                    .Select(e => new OlcLesson(e.Title, TimeZoneInfo.ConvertTime(e.StartUtc, Denmark),
                        TimeZoneInfo.ConvertTime(e.EndUtc, Denmark), e.Kind,
                        e.AttendanceMode is "physical" or "online" or "home" ? e.AttendanceMode : null)).ToArray();
                return new OlcClass(g.Key.Name,
                    lessons.LastOrDefault(e => e.Start <= utc && utc < e.End),
                    lessons.FirstOrDefault(e => e.Start > utc),
                    date > today ? lessons.ElementAtOrDefault(1) : null, lessons);
            }).ToArray();
        // On quiet days there is room for the next entries beyond this day.
        // Reuse the public activity filter and keep this query bounded.
        if (classes.Length > 2) return new(date, classes);
        var later = testRows is null
            ? await events.Where(e => e.StartUtc >= end).OrderBy(e => e.StartUtc).ThenBy(e => e.Id).Take(3).ToArrayAsync(ct)
            : testRows.Where(e => e.StartUtc >= end).OrderBy(e => e.StartUtc).ThenBy(e => e.Id).Take(3).ToArray();
        return new(date, classes, later.Select(e => new OlcUpcoming(e.Name, e.Title,
            TimeZoneInfo.ConvertTime(e.StartUtc, Denmark), TimeZoneInfo.ConvertTime(e.EndUtc, Denmark))).ToArray());
    }

    private static DateOnly LocalDate(DateTimeOffset time) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, Denmark).DateTime);

    // Recalculate both midnights because Danish days may last 23 or 25 hours.
    private static DateTimeOffset MidnightUtc(DateOnly day) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), Denmark);
}
