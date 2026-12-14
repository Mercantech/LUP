using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Storage;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

/// <summary>Finish staged uploads after conversion, including requests interrupted after receipt.</summary>
public sealed class ProjectVideoRewardWorker(IServiceScopeFactory scopes, ILogger<ProjectVideoRewardWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Project media reconciliation failed"); }
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    private async Task ProcessAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var requests = await db.ProjectMediaReceipts.AsNoTracking().Where(m => m.State == "received"
            && (m.Kind == "image" || db.FilePreviews.Any(p => p.FileId == m.FileAssetId && p.State != "processing" && p.State != "pending")))
            .Select(m => new { m.ProjectId, m.UploadId, m.ReceivedAtUtc }).ToListAsync(ct);
        var publisher = new ProjectMediaPublication(db);
        foreach (var request in requests.OrderBy(m => m.ReceivedAtUtc))
        {
            try { await publisher.PublishAsync(request.ProjectId, request.UploadId, ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Could not publish project upload {UploadId}", request.UploadId);
                await db.ProjectMediaReceipts.Where(m => m.ProjectId == request.ProjectId && m.UploadId == request.UploadId &&
                    m.State == "received").ExecuteUpdateAsync(s => s.SetProperty(m => m.State, "retry"), ct);
            }
            finally { db.ChangeTracker.Clear(); }
        }
        await publisher.LinkAccountsAsync(ct);

        // Delete only rejected and cancelled staging objects. Retain the receipt as an idempotency key.
        // Keep failed inputs for a day so a converter outage does not lose a deadline or the original participants.
        var cutoff = DateTimeOffset.UtcNow.AddDays(-1);
        var failures = await db.ProjectMediaReceipts.AsNoTracking().Where(m => m.State == "invalid" || m.State == "retry")
            .Select(m => new { m.FileAssetId, m.ReceivedAtUtc }).ToArrayAsync(ct);
        var expired = failures.Where(m => m.ReceivedAtUtc <= cutoff).Select(m => m.FileAssetId).ToArray();
        if (expired.Length > 0)
            await db.ProjectMediaReceipts.Where(m => expired.Contains(m.FileAssetId) && (m.State == "invalid" || m.State == "retry"))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.State, "expired"), ct);
        var obsolete = await db.FileAssets.Where(f => db.ProjectMediaReceipts.Any(m => m.FileAssetId == f.Id &&
            (m.State == "cancelled" || m.State == "expired" || m.State == "rule_changed"))
            && !db.FilePreviews.Any(p => p.FileId == f.Id && p.State == "processing")).Take(20).ToArrayAsync(ct);
        if (obsolete.Length == 0) return;
        var storage = scope.ServiceProvider.GetRequiredService<IObjectStorage>();
        if (!storage.IsConfigured) return;
        foreach (var asset in obsolete)
        {
            var preview = await db.FilePreviews.SingleOrDefaultAsync(p => p.FileId == asset.Id, ct);
            if (preview?.StorageKey != null) await storage.DeleteAsync(preview.StorageKey, ct);
            await storage.DeleteAsync(asset.Key, ct);
            if (preview != null) db.FilePreviews.Remove(preview);
            db.FileAssets.Remove(asset);
        }
        await db.SaveChangesAsync(ct);
    }
}
