using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Olc;

public sealed class OlcScreenStore(AppDbContext db, TimeProvider clock)
{
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(30);
    internal const int MaximumScreens = 256;
    private static readonly TimeSpan OnlineWindow = TimeSpan.FromSeconds(45);

    private IQueryable<OlcScreenState> Recent(DateTime now) =>
        db.OlcScreens.AsNoTracking().Where(s => s.LastSeenUtc > now - Retention);

    public async Task<OlcScreen[]> ListAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var screens = await Recent(now).OrderByDescending(s => s.LastSeenUtc).ThenBy(s => s.Id).ToArrayAsync(ct);
        return screens.Select(s => Describe(s, now)).ToArray();
    }

    public async Task<OlcScreen?> RenameAsync(Guid id, string name, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var screen = Recent(now).Where(s => s.Id == id);
        var updated = await screen.ExecuteUpdateAsync(u => u.SetProperty(s => s.Name, name), ct);
        return updated == 0 ? null : Describe(await screen.SingleAsync(ct), now);
    }

    public async Task<OlcScreen?> RecordAsync(Guid id, OlcHeartbeat heartbeat, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var screen = Recent(now).Where(s => s.Id == id);
        // Do not write the name. A heartbeat may overlap a rename by a teacher.
        var updated = await screen.ExecuteUpdateAsync(u => u
            .SetProperty(s => s.LastSeenUtc, now)
            .SetProperty(s => s.Theme, heartbeat.Theme)
            .SetProperty(s => s.Revision, heartbeat.Revision)
            .SetProperty(s => s.Width, heartbeat.Width)
            .SetProperty(s => s.Height, heartbeat.Height), ct);
        if (updated != 0) return Describe(await screen.SingleAsync(ct), now);

        // Serialize only first registrations across API replicas, not each 15s ping.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('olc_screens'))", ct);
        if (await screen.SingleOrDefaultAsync(ct) is { } existing) return Describe(existing, now);
        await DeleteExpiredAsync(ct);
        if (await db.OlcScreens.CountAsync(ct) >= MaximumScreens) return null;

        var row = new OlcScreenState
        {
            Id = id, Name = "Skærm " + id.ToString("N")[..4].ToUpperInvariant(),
            Theme = heartbeat.Theme, Revision = heartbeat.Revision, Width = heartbeat.Width,
            Height = heartbeat.Height, LastSeenUtc = now
        };
        db.OlcScreens.Add(row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Describe(row, now);
    }

    internal Task<int> DeleteExpiredAsync(CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow().UtcDateTime - Retention;
        return db.OlcScreens.Where(s => s.LastSeenUtc <= cutoff).ExecuteDeleteAsync(ct);
    }

    private static OlcScreen Describe(OlcScreenState row, DateTime now) =>
        new(row.Id, row.Name, row.Theme, row.Revision, row.Width, row.Height,
            DateTime.SpecifyKind(row.LastSeenUtc, DateTimeKind.Utc), now - row.LastSeenUtc < OnlineWindow);
}

// Purge even when all screens have been switched off and nobody opens the controls.
internal sealed class OlcScreenCleanup(IServiceScopeFactory scopes, ILogger<OlcScreenCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<OlcScreenStore>().DeleteExpiredAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "OLC screen cleanup failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
