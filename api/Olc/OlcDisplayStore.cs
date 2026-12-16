using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Services;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Olc;

public sealed class OlcDisplayStore(AppDbContext db, TimeProvider clock, ILogger<OlcDisplayStore>? log = null)
{
    internal static bool SupportsTheme(string? theme) => theme is "local" or "month" or "system" or "light"
        or "dark" or "christmas" or "newyear" or "hacker" or "arcade" or "birthday" or "valentine" or "easter";

    public async Task<OlcDisplaySettings> ReadAsync(CancellationToken ct)
    {
        var row = await db.OlcDisplays.AsNoTracking().SingleAsync(ct);
        var expired = row.MessageUntil <= clock.GetUtcNow();
        return new(row.Theme, row.ShowSchedule, row.ShowTeachers, row.ShowDeployments,
            expired ? null : row.Message, expired ? null : row.MessageUntil, row.PageSeconds, row.Revision,
            row.LayoutJson is null ? null : JsonSerializer.Deserialize<OlcLayout>(row.LayoutJson),
            row.DeploymentCount, row.ShowCommitMessages, row.ScheduleCount,
            row.ExtrasJson is null ? null : JsonSerializer.Deserialize<OlcExtras>(row.ExtrasJson));
    }

    public async Task<OlcDisplaySettings> ReadForScreenAsync(CancellationToken ct)
    {
        var settings = await ReadAsync(ct);
        if (settings.Extras?.ShowQuote != true) return settings;

        // A teacher can change today's selection without publishing a new OLC layout revision.
        try
        {
            var today = DailyQuoteCalendar.Today(clock);
            var quote = await DailyQuoteCalendar.CurrentAsync(db, today, ct);
            return settings with { Quote = quote?.Quote };
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log?.LogWarning("OLC daily quote unavailable ({Error})", ex.GetType().Name);
            return settings with { QuoteUnavailable = true };
        }
    }

    public async Task<OlcDisplaySettings?> TrySaveAsync(OlcDisplaySettings settings, CancellationToken ct)
    {
        // A single compare-and-swap also handles concurrent saves from two different computers.
        var next = settings with { Revision = checked(settings.Revision + 1), Quote = null, QuoteUnavailable = false };
        var layout = next.Layout is null ? null : JsonSerializer.Serialize(next.Layout);
        var extras = next.Extras is null ? null : JsonSerializer.Serialize(next.Extras);
        var changed = await db.OlcDisplays.Where(row => row.Id == 1 && row.Revision == settings.Revision)
            .ExecuteUpdateAsync(update => update
                .SetProperty(row => row.Theme, next.Theme)
                .SetProperty(row => row.ShowSchedule, next.ShowSchedule)
                .SetProperty(row => row.ShowTeachers, next.ShowTeachers)
                .SetProperty(row => row.ShowDeployments, next.ShowDeployments)
                .SetProperty(row => row.PageSeconds, next.PageSeconds)
                .SetProperty(row => row.LayoutJson, layout)
                .SetProperty(row => row.ExtrasJson, extras)
                .SetProperty(row => row.DeploymentCount, next.DeploymentCount)
                .SetProperty(row => row.ShowCommitMessages, next.ShowCommitMessages)
                .SetProperty(row => row.ScheduleCount, next.ScheduleCount)
                .SetProperty(row => row.Message, next.Message)
                .SetProperty(row => row.MessageUntil, next.MessageUntil)
                .SetProperty(row => row.Revision, next.Revision), ct);
        return changed == 1 ? next : null;
    }
}
