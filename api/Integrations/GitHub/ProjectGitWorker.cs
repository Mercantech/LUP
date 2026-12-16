using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Learning;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Integrations.GitHub;

// Policies and repository rows are durable work items. Never hold a group lock during network calls.
public sealed class ProjectGitWorker(IServiceScopeFactory scopes, ILogger<ProjectGitWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "GitHub-synkronisering forsøges igen."); }
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var active = ProjectAccess.Active(db).Where(p => !p.GitPaused);
        var expired = DateTimeOffset.UtcNow.AddMinutes(-5);
        var retry = DateTimeOffset.UtcNow.AddMinutes(-15);
        var stale = db.ProjectGitGrants.Where(g =>
            !active.Any(p => p.Id == g.ProjectId) ||
            !db.LearningGroupMembers.Any(m => m.GroupId == g.ProjectId && m.Membership.UserSub == g.UserSub) ||
            !db.GitHubAccountProfiles.Any(p => p.GitHubId == g.GitHubId && p.UserSub == g.UserSub));
        // Classroom assignments can reserve a repository before a hold has a Git policy.
        // Pausing creation must still let the worker revoke stale grants on existing repos.
        var paused = db.ProjectGitPolicies.Where(p => p.Paused).Select(p => p.HoldId)
            .Union(db.ProjectHoldSettings.Where(h => h.AutomationPaused).Select(h => h.HoldId));
        var candidates = db.ProjectRepositories.Where(r => r.RepositoryId != null ||
            !db.GroupProjects.Any(p => p.Id == r.ProjectId && paused.Contains(p.HoldId))).Where(r =>
            r.Status == "pending" || r.Status == "provisioning" || r.Status == "error" || r.Status == "access" ||
            (r.Status == "archived" && active.Any(p => p.Id == r.ProjectId)) ||
            r.Status == "ready" && (!active.Any(p => p.Id == r.ProjectId) || stale.Any(g => g.ProjectId == r.ProjectId)))
            .Select(r => new { r.ProjectId, r.Status, r.CheckedUtc });
        // SQLite cannot compare DateTimeOffset with <. PostgreSQL applies the cutoff and batch size in SQL.
        if (db.Database.IsNpgsql())
            candidates = candidates.Where(r => r.CheckedUtc == null ||
                (r.Status != "provisioning" || r.CheckedUtc < expired) &&
                (r.Status != "error" && r.Status != "access" || r.CheckedUtc < retry)).Take(20);
        var existing = (await candidates.ToArrayAsync(ct)).Where(r => r.CheckedUtc == null || r.Status switch
        {
            "provisioning" => r.CheckedUtc < expired,
            "error" or "access" => r.CheckedUtc < retry,
            _ => true
        }).Take(20).Select(r => r.ProjectId);
        var managed = scope.ServiceProvider.GetRequiredService<GitHubClassroomClient>().ManagedGit;
        var automatic = ProjectGitService.AutomaticCandidates(db, managed);
        var destinations = ProjectGitService.Destinations(db);
        var create = await active.Where(p => !paused.Contains(p.HoldId) &&
            (automatic.Any(a => a.Id == p.Id) || db.ProjectGitPolicies.Any(x => x.HoldId == p.HoldId &&
                (p.DeferredStandardRepository ? x.AllowEmpty : x.AutoProvision) &&
                destinations.Any(b => b.Id == x.BindingId && b.HoldId == x.HoldId)))
            && !db.ProjectRepositories.Any(r => r.ProjectId == p.Id)).Select(p => p.Id).Take(10).ToArrayAsync(ct);
        foreach (var id in existing.Concat(create))
        {
            await using var job = scopes.CreateAsyncScope();
            var service = job.ServiceProvider.GetRequiredService<ProjectGitService>();
            try
            {
                if (create.Contains(id)) await service.EnsureAsync(id, null, ct);
                await service.SyncAsync(id, null, null, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            { logger.LogWarning(ex, "Projekt {ProjectId} afventer GitHub.", id); }
        }
    }
}
