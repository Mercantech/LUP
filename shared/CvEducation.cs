using System.Globalization;

namespace Mercantec.Tech.Contracts;

public sealed record CvEducation(DateOnly AsOf, CvItem[] Items, string? Notice);

public static class CvEducationDates
{
    public static bool Valid(DateOnly? start, DateOnly? end, DateOnly today) =>
        (start is null || start <= today) && (end is null || (start.HasValue && end >= start && end <= today));

    public static string Range(DateOnly start, DateOnly? end) =>
        $"{start.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)} – {end?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? "nu"}";

    public static string Duration(DateOnly start, DateOnly end)
    {
        var months = (end.Year - start.Year) * 12 + end.Month - start.Month;
        if (start.AddMonths(months) > end) months--;
        if (months < 1)
        {
            var days = end.DayNumber - start.DayNumber + 1;
            return days == 1 ? "1 dag" : $"{days} dage";
        }
        var years = months / 12;
        var rest = months % 12;
        return string.Join(" og ", new[] { years > 0 ? $"{years} år" : null,
            rest == 1 ? "1 måned" : rest > 0 ? $"{rest} måneder" : null }.Where(x => x is not null));
    }
}
