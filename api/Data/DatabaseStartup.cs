using Mercantec.Tech.Api.Notebooks;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Mercantec.Tech.Api.Data;

internal static class DatabaseStartup
{
    internal static async Task InitializeAsync(AppDbContext db, bool previewOnly, ILogger logger, CancellationToken stopping)
    {
        if (!previewOnly)
        {
            await db.Database.MigrateAsync(stopping);
            await NotebookDefaults.EnsureAsync(db, stopping);
            return;
        }

        // Compose starts the worker as soon as the API process exists. The schema
        // may still be changing. Only the API may write migration history or seed data.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        limit.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            var waiting = false;
            while (true)
            {
                try
                {
                    if (!(await db.Database.GetPendingMigrationsAsync(limit.Token)).Any())
                    {
                        if (waiting) logger.LogInformation("API database migrations are complete");
                        return;
                    }
                }
                catch (NpgsqlException error) when (error.IsTransient && !limit.IsCancellationRequested)
                {
                    // PostgreSQL may still be recovering during a cold start.
                }

                if (!waiting) logger.LogInformation("Waiting for the API to finish database migrations");
                waiting = true;
                await Task.Delay(TimeSpan.FromSeconds(2), limit.Token);
            }
        }
        catch (OperationCanceledException ex) when (!stopping.IsCancellationRequested && limit.IsCancellationRequested)
        {
            throw new TimeoutException("The API did not finish database migrations within five minutes.", ex);
        }
    }
}
