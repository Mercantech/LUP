using Mercantec.Tech.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

/// <summary>Upgrade active projects on startup without submitting old work. New groups
/// get their quests in the same transaction that creates the project.</summary>
internal sealed class ProjectQuestBackfill(IServiceScopeFactory scopes, ILogger<ProjectQuestBackfill> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                if (await RunBatchAsync(db, stoppingToken) == 0) return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not initialize automatic project quests");
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }
    }

    internal static async Task<int> RunBatchAsync(AppDbContext db, CancellationToken ct)
    {
        var ids = await ProjectAccess.Active(db).Select(p => p.HoldId).Distinct()
            .Where(id => db.LearningQuests.Count(q => q.HoldId == id && q.ProjectRequirement != null && q.LogbookProjectId == null) < 4)
            .OrderBy(id => id).Take(20).ToArrayAsync(ct);
        foreach (var id in ids) await ProjectQuestDefaults.EnsureAsync(db, id, ct);
        return ids.Length;
    }
}
