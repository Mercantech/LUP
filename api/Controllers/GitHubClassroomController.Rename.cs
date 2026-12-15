using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class GitHubClassroomController
{
    [HttpPut("projects/{id:guid}/name")]
    public async Task<IActionResult> RenameRepository(Guid id, RenameProjectRepository input, CancellationToken ct)
    {
        // ReadableProjects is restricted to current group members and teachers of the active hold.
        var projects = new ProjectAccess(db).ReadableProjects(User).Where(p => p.Id == id);
        var holdId = await projects.Select(p => (Guid?)p.HoldId).SingleOrDefaultAsync(ct);
        if (holdId == null) return NotFound();
        if (!RenameProjectRepository.IsValid(input.Name)) throw Failure(400, RenameProjectRepository.Hint);

        var rows = db.ProjectRepositories.Where(r => r.ProjectId == id);
        var repo = await rows.AsNoTracking().SingleOrDefaultAsync(ct);
        if (repo?.RepositoryId is not long repositoryId || repositoryId <= 0 ||
            string.IsNullOrWhiteSpace(repo.ProvisionName) || string.IsNullOrWhiteSpace(repo.FullName))
            throw Failure(409, "Kun projektets eget repository i Mercantec-GHC kan omdøbes.");
        if (repo.FullName != input.ExpectedFullName || repo.Status != "ready")
            throw Failure(409, "Projektets repository er ændret eller opdateres. Hent det igen.");

        var binding = await db.ClassroomBindings.AsNoTracking()
            .SingleOrDefaultAsync(b => b.Id == repo.BindingId && b.HoldId == holdId, ct);
        if (binding == null || !ProjectGitDefaults.IsDestination(binding.OrganizationId, binding.Login))
            throw Failure(409, "Projektets organisation skal være Mercantec-GHC.");

        var enabled = projects.Where(p => p.HoldId == holdId && !p.GitPaused &&
            !db.ProjectGitPolicies.Any(x => x.HoldId == p.HoldId && x.Paused) &&
            !db.ProjectHoldSettings.Any(x => x.HoldId == p.HoldId && x.AutomationPaused));
        if (!await enabled.AnyAsync(ct)) throw Failure(409, "Projektets Git-forbindelse er sat på pause.");

        // Use the same expiring lease as the worker. No database lock is held during GitHub calls.
        var now = DateTimeOffset.UtcNow;
        var locked = await rows.Where(r => r.Version == repo.Version && r.Status == "ready")
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.Version, r => r.Version + 1)
                .SetProperty(r => r.Status, "provisioning").SetProperty(r => r.CheckedUtc, now), ct);
        if (locked != 1) throw Failure(409, "GitHub opdateres allerede. Prøv igen om lidt.");
        var lease = rows.Where(r => r.Status == "provisioning" && r.Version == repo.Version + 1 && r.RepositoryId == repositoryId);

        ClassroomGitHubRepository remote;
        try
        {
            remote = await github.RenameProjectAsync(ProjectGitService.Credential(binding), id, repositoryId,
                repo.ProvisionName, repo.IsPublic, input, () => enabled.AnyAsync(p => lease.Any(), ct), ct);
        }
        catch (ClassroomGitHubException ex) when (ex.StatusCode < 500)
        {
            await lease.ExecuteUpdateAsync(set => set.SetProperty(r => r.Status, "ready")
                .SetProperty(r => r.Version, r => r.Version + 1), ct);
            throw;
        }

        // If the request is interrupted after the write, the expired lease lets the worker
        // reconcile by immutable ID. Historical submission URLs and README snapshots stay intact.
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            var pullRequest = repo.PullRequestNumber is int number ? $"{remote.HtmlUrl}/pull/{number}" : null;
            var saved = await lease.ExecuteUpdateAsync(set => set.SetProperty(r => r.Status, "ready")
                .SetProperty(r => r.FullName, remote.FullName).SetProperty(r => r.Url, remote.HtmlUrl)
                .SetProperty(r => r.PullRequestUrl, pullRequest)
                .SetProperty(r => r.Version, r => r.Version + 1), ct);
            if (saved != 1) throw Failure(409, "Projektets repository er ændret. Synkronisér igen.");
            await db.ClassroomWorkspaces.Where(w => w.GroupId == id && w.RepositoryId == repositoryId)
                .ExecuteUpdateAsync(set => set.SetProperty(w => w.FullName, remote.FullName)
                    .SetProperty(w => w.Url, remote.HtmlUrl), ct);
            await tx.CommitAsync(ct);
        }
        if (remote.FullName.Split('/')[1] != input.Name)
            throw Failure(409, "Navnet er ændret på GitHub. Hent det nye navn, før du prøver igen.");
        return await ProjectGit(id, ct);
    }
}
