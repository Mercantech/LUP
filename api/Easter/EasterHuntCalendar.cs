using System.Globalization;

namespace Mercantec.Tech.Api.Easter;

public sealed record EasterHuntMonth(string Key, string Label, long EndsAtUnixSeconds);

public static class EasterHuntCalendar
{
    private static readonly TimeZoneInfo Copenhagen = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    public static EasterHuntMonth MonthAt(DateTimeOffset utc, int offset = 0)
    {
        var local = TimeZoneInfo.ConvertTime(utc, Copenhagen);
        var first = new DateTime(local.Year, local.Month, 1, 0, 0, 0, DateTimeKind.Unspecified).AddMonths(offset);
        var end = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(first.AddMonths(1), Copenhagen));
        return new(first.ToString("yyyy-MM", CultureInfo.InvariantCulture), first.ToString("MMMM yyyy", Danish), end.ToUnixTimeSeconds());
    }
}
