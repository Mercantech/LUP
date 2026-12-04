using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Integrations.Lectio;
using Mercantec.Tech.Api.Wordle;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Students;

internal sealed class CvEducationReader(AppDbContext db, LectioCollectorClient collector)
{
    internal async Task<CvEducation> Read(Guid sub, string? bearer, DateOnly today, CancellationToken ct)
    {
        var items = new List<CvItem>();
        string? linkedId = null, workplace = null, notice = null;
        if (bearer is not null)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            try
            {
                var own = await collector.GetMyStudentAsync(bearer, timeout.Token);
                linkedId = Text(own, "lectioId");
                if (linkedId is not null)
                {
                    if (own.TryGetProperty("meta", out var meta) && meta.ValueKind == JsonValueKind.Object &&
                        meta.TryGetProperty("workplace", out var place)) workplace = Text(place, "name");
                    var plan = await collector.GetStudieplanAsync(linkedId, bearer, timeout.Token);
                    if (!string.Equals(Text(plan, "elevId"), linkedId, StringComparison.Ordinal))
                        throw new JsonException("Unexpected student plan");
                    items.AddRange(FromPlan(plan, today));
                }
                else notice = "Der er ingen tilknyttet Lectio-elev.";
            }
            catch (LectioCollectorException ex) when (ex.StatusCode == 403 && linkedId is null)
            { notice = "Lectio-oplysninger kræver en tilknyttet elevkonto."; }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or LectioCollectorException or JsonException or OperationCanceledException)
            { notice = "Lectios studieplan kunne ikke hentes. LUP-oplysningerne vises stadig."; }
        }
        var ownHolds = db.Memberships.Where(m => m.UserSub == sub).Select(m => m.HoldId);
        var holds = await db.Hold.Where(h => ownHolds.Contains(h.Id)).OrderBy(h => h.Forloeb.Name)
            .Select(h => new { h.Id, h.Name, Course = h.Forloeb.Name }).ToArrayAsync(ct);
        items.AddRange(holds.Select(h => new CvItem($"education-hold-{h.Id}", h.Course,
            h.Name == h.Course ? "Forløb på LUP" : $"Forløb på LUP · {h.Name}")));
        var subjects = await db.HoldLearningGoals.Where(g => ownHolds.Contains(g.HoldId))
            .Select(g => new { g.SubjectCode, g.SubjectName }).Distinct().OrderBy(g => g.SubjectName).ToArrayAsync(ct);
        items.AddRange(subjects.Select(s => new CvItem($"education-subject-{s.SubjectCode}", s.SubjectName,
            $"Holdfag med læringsmål i LUP · Fag {s.SubjectCode}")));
        var electives = await db.Electives.Where(e => e.Status != "draft" && e.Status != "template" &&
            (e.StartsOn == null || e.StartsOn <= today) && e.Enrollments.Any(p => p.UserSub == sub ||
                (p.UserSub == null && linkedId != null && p.LectioId == linkedId)))
            .OrderBy(e => e.Title).Select(e => new { e.Id, e.Title, e.StartsOn, e.EndsOn }).ToArrayAsync(ct);
        items.AddRange(electives.Select(e => new CvItem($"education-elective-{e.Id}", e.Title,
            "Tilmeldt valgfag i LUP" + (e.StartsOn is DateOnly start ? $" · Fra {start:dd.MM.yyyy}" : "") +
            (e.EndsOn is DateOnly end ? $" · Til {end:dd.MM.yyyy}" : ""))));

        var details = await db.StudentDirectoryDetails.Where(d => (d.LectioId == null && d.UserSub == sub) ||
            (linkedId != null && d.LectioId == linkedId && (d.UserSub == null || d.UserSub == sub)))
            .ToArrayAsync(ct);
        var corrections = details.OrderByDescending(d => d.UpdatedAtUtc).ToArray();
        var lastPassed = corrections.Select(d => d.LastPassedSchoolPeriod).FirstOrDefault(s => s != null);
        var current = corrections.Select(d => d.CurrentSchoolPeriod).FirstOrDefault(s => s != null);
        var lupWorkplace = corrections.Select(d => d.WorkplaceName).FirstOrDefault(s => s != null);
        if (!string.IsNullOrWhiteSpace(lastPassed)) items.Add(new("education-passed", lastPassed, "Sidst beståede skoleforløb · LUP"));
        if (!string.IsNullOrWhiteSpace(current)) items.Add(new("education-current", current, "Aktuelt skoleforløb · LUP"));
        if (!string.IsNullOrWhiteSpace(lupWorkplace ?? workplace))
            items.Add(new("education-workplace", (lupWorkplace ?? workplace)!, lupWorkplace is null ? "Læreplads · Lectio" : "Læreplads · LUP"));
        return new(today, items.DistinctBy(i => i.Id).ToArray(), notice);
    }

    private static string? Text(JsonElement el, string key) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString()!.Trim() : null;

    private static JsonElement[] Rows(JsonElement el, string key) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().ToArray() : [];

    private static DateOnly? Date(JsonElement el, string key)
    {
        var text = Text(el, key);
        if (DateOnly.TryParseExact(text, ["yyyy-MM-dd", "dd-MM-yyyy", "d-M-yyyy", "dd.MM.yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
        return text?.Contains('T') == true && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var stamp)
            ? WordleRules.LocalDate(stamp) : null;
    }

    private static string Key(string kind, string title, DateOnly start) =>
        "lectio-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(FormattableString.Invariant($"{kind}|{title}|{start:yyyy-MM-dd}"))));

    internal static List<CvItem> FromPlan(JsonElement plan, DateOnly today)
    {
        var items = new List<CvItem>();
        var spans = new List<(DateOnly Start, DateOnly End)>();
        foreach (var period in Rows(plan, "schoolPeriods"))
        {
            var name = Text(period, "name");
            var end = Date(period, "endDate");
            if (name is null || Date(period, "startDate") is not DateOnly start || start > today || end < start) continue;
            items.Add(new(Key("period", name, start), name, end is DateOnly finish
                ? $"Skoleforløb · Lectio · {CvEducationDates.Range(start, finish)}"
                : $"Skoleforløb · Lectio · Fra {start:dd.MM.yyyy}"));
            if (end.HasValue) spans.Add((start, end.Value < today ? end.Value : today));
        }
        if (spans.Count != 0)
        {
            int days = 0, last = -1;
            foreach (var span in spans.OrderBy(s => s.Start))
            {
                days += Math.Max(0, span.End.DayNumber - Math.Max(last + 1, span.Start.DayNumber) + 1);
                last = Math.Max(last, span.End.DayNumber);
            }
            var first = spans.Min(s => s.Start);
            var latest = spans.Max(s => s.End);
            items.Insert(0, new("education-school-days", "Periode dækket af studieplanen",
                $"{CvEducationDates.Range(first, latest)} · {CvEducationDates.Duration(first, latest)} fra første til seneste registrerede skoledag. " +
                $"Heraf {days} kalenderdag{(days == 1 ? "" : "e")} i skoleperioder · Lectio"));
        }
        foreach (var lane in Rows(plan, "timeline"))
        {
            var title = Text(lane, "title")?.ToLowerInvariant();
            var education = title is "uddannelse" or "uddannelser" or "uddannelsesforløb";
            if (!education && title is not ("fag" or "skolefag" or "valgfag" or "grundfag" or "undervisningsfag")) continue;
            foreach (var bar in Rows(lane, "bars"))
            {
                var name = Text(bar, "label");
                var end = Date(bar, "end");
                if (name is null || Date(bar, "start") is not DateOnly start || start > today || end < start) continue;
                var type = education ? "Uddannelse" : "Fag";
                var dates = end is null ? $"Fra {start:dd.MM.yyyy}" : CvEducationDates.Range(start, end);
                var elapsed = education && end.HasValue ? " · " + CvEducationDates.Duration(start, end.Value < today ? end.Value : today) + (end.Value > today ? " til dato" : "") : "";
                items.Add(new(Key(type, name, start), name, $"{type} · Lectio · {dates}{elapsed}"));
            }
        }
        return items;
    }
}
