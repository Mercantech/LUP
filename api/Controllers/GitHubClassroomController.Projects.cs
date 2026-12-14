using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class GitHubClassroomController
{
    [HttpGet("holds/{holdId:guid}/project-git")]
    public async Task<IActionResult> ProjectPolicy(Guid holdId, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        var policy = await db.ProjectGitPolicies.AsNoTracking().SingleOrDefaultAsync(p => p.HoldId == holdId, ct);
        if (policy == null)
        {
            var draft = await db.ProjectHoldSettings.AsNoTracking().SingleOrDefaultAsync(p => p.HoldId == holdId, ct);
            if (draft == null) return NoContent();
            return Ok(new SaveProjectGitPolicy(Guid.Empty, draft.AllowEmpty,
                (draft.Templates ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
        }
        return Ok(new SaveProjectGitPolicy(policy.BindingId, policy.AllowEmpty,
            ProjectGitService.Options(policy).Select(x => x.FullName).ToArray(), policy.Version, policy.Paused));
    }

    [HttpPut("holds/{holdId:guid}/project-git")]
    public async Task<IActionResult> SetProjectPolicy(Guid holdId, SaveProjectGitPolicy input, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct) || await OwnBinding(holdId, input.BindingId, ct) is not { } binding)
            return NotFound();
        var existing = await db.ProjectGitPolicies.SingleOrDefaultAsync(p => p.HoldId == holdId, ct);
        if (input.Version != (existing?.Version ?? 0)) throw Failure(409, "Git-indstillingerne er ændret. Hent dem igen.");
        var replacement = await ProjectGitService.MakePolicyAsync(github, binding, input.AllowEmpty, input.Templates, ct);
        replacement.Paused = input.Paused;
        if (existing == null) db.ProjectGitPolicies.Add(replacement);
        else
        {
            replacement.Version = existing.Version + 1;
            db.Entry(existing).CurrentValues.SetValues(replacement);
        }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { throw Failure(409, "Git-indstillingerne er ændret. Hent dem igen."); }
        return await ProjectPolicy(holdId, ct);
    }

    [HttpPost("holds/{holdId:guid}/project-git/pause")]
    public async Task<IActionResult> PauseProjectGit(Guid holdId, bool paused, int version, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        var changed = await db.ProjectGitPolicies.Where(p => p.HoldId == holdId && p.Version == version)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.Paused, paused).SetProperty(p => p.Version, p => p.Version + 1), ct);
        if (changed == 0) throw Failure(409, "Git-indstillingerne er ændret. Hent dem igen.");
        return await ProjectPolicy(holdId, ct);
    }

    [HttpPost("holds/{holdId:guid}/project-templates/{bindingId:guid}")]
    [RequestSizeLimit(1024 * 1024)]
    public async Task<IActionResult> CreateProjectTemplate(Guid holdId, Guid bindingId, CreateProjectTemplate input, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct) || await OwnBinding(holdId, bindingId, ct) is not { } binding) return NotFound();
        return Ok(await github.CreateTemplateAsync(Credential(binding), input, ct));
    }

    [HttpGet("projects/{id:guid}")]
    public async Task<IActionResult> ProjectGit(Guid id, CancellationToken ct)
    {
        var projects = new ProjectAccess(db);
        if (!await projects.CanReadAsync(id, User, ct)) return NotFound();
        return Ok(await new ProjectGitService(db, github).StateAsync(id, Subject, await projects.CanEditAsync(id, User, ct), ct));
    }

    [HttpPost("projects/{id:guid}/choose")]
    public async Task<IActionResult> ChooseProjectGit(Guid id, ChooseProjectRepository input, CancellationToken ct)
    {
        if (!await new ProjectAccess(db).CanEditAsync(id, User, ct)) return NotFound();
        var git = new ProjectGitService(db, github);
        if (await git.EnsureAsync(id, input, ct) is not { } repo) throw Failure(409, "Git mangler opsætning fra underviseren.");
        if (repo.Status == "pending") await git.SyncAsync(id, null, null, ct);
        return await ProjectGit(id, ct);
    }

    [HttpPost("projects/{id:guid}/sync")]
    public async Task<IActionResult> SyncProjectGit(Guid id, [FromQuery] long? githubId, CancellationToken ct)
    {
        var projects = new ProjectAccess(db);
        if (!await projects.CanEditAsync(id, User, ct) && !await projects.CanManageAsync(id, User, ct)) return NotFound();
        var git = new ProjectGitService(db, github);
        if (githubId is long account)
        {
            var subject = Subject;
            if (!await db.LearningGroupMembers.AnyAsync(m => m.GroupId == id && m.Membership.UserSub == subject, ct))
                return NotFound();
            await VerifiedAccount(account, ct);
        }
        if (await git.EnsureAsync(id, null, ct) == null)
            throw Failure(409, "Afvent opsætning eller vælg repository først.");
        await git.SyncAsync(id, Subject, githubId, ct);
        return await ProjectGit(id, ct);
    }

    [HttpGet("projects/{id:guid}/readme")]
    public async Task<IActionResult> ProjectReadme(Guid id, CancellationToken ct)
    {
        if (!await new ProjectAccess(db).CanReadAsync(id, User, ct)) return NotFound();
        var result = await new ProjectGitService(db, github).SyncReadmeAsync(id, null, null, ct);
        if (!await new ProjectAccess(db).CanReadAsync(id, User, ct)) return NotFound();
        return Ok(result);
    }

    [HttpPut("projects/{id:guid}/readme")]
    [RequestSizeLimit(2 * 1024 * 1024)]
    public async Task<IActionResult> UpdateProjectReadme(Guid id, SaveProjectReadme edit, CancellationToken ct)
    {
        if (!await new ProjectAccess(db).CanEditAsync(id, User, ct) ||
            !await ProjectAccess.Active(db).AnyAsync(p => p.Id == id && !p.GitPaused, ct)) return NotFound();
        var result = await new ProjectGitService(db, github).SyncReadmeAsync(id, edit, Subject, ct);
        if (!await new ProjectAccess(db).CanReadAsync(id, User, ct)) return NotFound();
        return Ok(result);
    }
}
