using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Services;

internal static class DailyQuoteCalendar
{
    private static readonly TimeZoneInfo Denmark = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    public static DateOnly Today(TimeProvider clock) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Denmark).DateTime);

    // Both the student page and the code-protected dashboard expose only the selected text and source.
    public static Task<DailyQuoteToday?> CurrentAsync(AppDbContext db, DateOnly day, CancellationToken ct) =>
        db.DailyQuotes.AsNoTracking().Where(q => q.Day == day && !q.Dismissed)
            .Select(q => new DailyQuoteToday(day, q.Text, q.Source)).SingleOrDefaultAsync(ct);
}
