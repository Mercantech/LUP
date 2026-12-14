using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class GroupProjectsController
{
    private Task<bool> Manages(Guid holdId, CancellationToken ct) =>
        new CourseAccess(db).AccessibleHolds(User, true).AnyAsync(h => h.Id == holdId && !h.Archived, ct);

    [HttpPut("hold/{holdId:guid}/automation")]
    public async Task<IActionResult> Automation(Guid holdId, ProjectSwitch input, CancellationToken ct)
    {
        if (!await Manages(holdId, ct)) return NotFound();
        var setup = await db.ProjectHoldSettings.SingleOrDefaultAsync(s => s.HoldId == holdId, ct);
        if (setup == null)
        {
            setup = new ProjectHoldSettings { HoldId = holdId, TeacherSub = UserClaims.GetSub(User)!.Value,
                RequestId = Guid.NewGuid(), AllowEmpty = true };
            db.ProjectHoldSettings.Add(setup);
        }
        if (setup.Version != input.Version) return Conflict();
        setup.AutomationPaused = input.Paused;
        setup.Version++;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Conflict(); }
        return NoContent();
    }

    [HttpGet("hold/{holdId:guid}/import")]
    public async Task<IActionResult> Preview(Guid holdId, CancellationToken ct)
    {
        if (!await Manages(holdId, ct)) return NotFound();
        var groups = await db.LearningGroups.AsNoTracking().Where(g => g.HoldId == holdId).OrderBy(g => g.Name)
            .Select(g => new
            {
                g.Id, g.Name, Members = g.Members.Count,
                Created = db.GroupProjects.Any(p => p.Id == g.Id),
                Archived = db.LearningGroupSets.Any(s => s.Id == g.GroupSetId && s.Archived) ||
                    db.GroupProjects.Any(p => p.Id == g.Id && p.Archived),
                Paused = db.GroupProjects.Any(p => p.Id == g.Id && p.GitPaused),
                Current = db.ProjectRepositories.Where(r => r.ProjectId == g.Id).Select(r => r.RepositoryId).FirstOrDefault(),
                Submissions = db.QuestSubmissions.Count(s => s.GroupId == g.Id && s.Revisions.Any()),
                Repos = db.ClassroomWorkspaces.Where(w => w.GroupId == g.Id &&
                    db.LearningQuests.Any(q => q.Id == w.QuestId && q.HoldId == holdId))
                    .Select(w => new ExistingProjectRepo(w.Id, w.FullName ?? w.RepositoryName, w.RepositoryId)).ToArray()
            }).ToArrayAsync(ct);
        return Ok(new ProjectImportPreview(groups.Select(g => new ProjectImportRow(g.Id, g.Name, g.Archived,
            g.Created, g.Members, g.Submissions, g.Current, g.Repos, g.Paused)).ToArray(),
            await db.LearningQuests.Where(q => q.HoldId == holdId && q.GameDesignSlot.HasValue).OrderBy(q => q.GameDesignSlot)
                .Select(q => q.Title).ToArrayAsync(ct),
            await db.FileAssets.CountAsync(f => f.HoldId == holdId, ct),
            await db.ProjectImportLogs.CountAsync(l => l.HoldId == holdId, ct)));
    }

    [HttpPost("hold/{holdId:guid}/import")]
    public async Task<IActionResult> Import(Guid holdId, ProjectImportSelection input, CancellationToken ct)
    {
        if (!await Manages(holdId, ct)) return NotFound();
        if (input.Repositories == null || input.EnableGit == null || input.Repositories.Count > 0 && input.EnableGit.Length > 0)
            return BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var ids = (await db.LearningGroups.Where(g => g.HoldId == holdId).Select(g => g.Id).ToArrayAsync(ct)).ToHashSet();
        if (!ids.IsSupersetOf(input.Repositories.Keys) || !ids.IsSupersetOf(input.EnableGit)) return BadRequest();
        var before = await db.GroupProjects.CountAsync(p => p.HoldId == holdId, ct);
        try
        {
            await db.StageProjectsAsync(ids, [], ct);
            await db.SaveChangesAsync(ct);
            var targets = input.Repositories.Keys.Concat(input.EnableGit).Distinct().ToArray();
            if (await ProjectAccess.Active(db).CountAsync(p => p.HoldId == holdId && targets.Contains(p.Id), ct) != targets.Length)
                return BadRequest();
            foreach (var (id, workspace) in input.Repositories)
            {
                if (!await ProjectGitService.AttachLegacyAsync(db, id, workspace, ct)) return Conflict(new { error = "repo_conflict" });
                db.GroupProjects.Local.Single(p => p.Id == id).GitPaused = false;
            }
            // Only a separate, explicit action can enable provisioning after a previous import.
            foreach (var id in input.EnableGit.Distinct())
            {
                var project = db.GroupProjects.Local.Single(p => p.Id == id);
                if (before != ids.Count || !project.Imported || await db.ClassroomWorkspaces.AnyAsync(w => w.GroupId == id, ct))
                    return Conflict(new { error = "review_existing_repo" });
                project.GitPaused = false;
            }
            db.ProjectImportLogs.Add(new() { Id = Guid.NewGuid(), HoldId = holdId, TeacherSub = UserClaims.GetSub(User)!.Value,
                Created = ids.Count - before, Reused = input.Repositories.Count, ImportedAtUtc = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return NoContent();
        }
        catch (DbUpdateException) { return Conflict(new { error = "import_changed" }); }
    }
}
