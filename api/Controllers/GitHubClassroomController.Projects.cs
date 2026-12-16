using Mercantec.Tech.Api.Data.Entities;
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
        var settings = await db.ProjectHoldSettings.AsNoTracking().SingleOrDefaultAsync(p => p.HoldId == holdId, ct);
        if (policy == null && settings == null && !github.ManagedGit) return NoContent();
        var bindingId = policy?.BindingId ?? Guid.Empty;
        if (policy != null && await db.ClassroomBindings.AnyAsync(b => b.Id == policy.BindingId && b.TeacherSub == Guid.Empty, ct))
            bindingId = Guid.Empty;
        var templates = policy == null
            ? (settings?.Templates ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : ProjectGitService.Options(policy).Select(x => x.FullName).ToArray();
        return Ok(new SaveProjectGitPolicy(bindingId, policy?.AllowEmpty ?? settings?.AllowEmpty ?? true, templates,
            policy?.Version ?? 0, policy?.Paused ?? false, settings?.SubjectName, github.ManagedGit,
            github.ManagedGit ? github.ManagedTemplates : null));
    }

    [HttpPut("holds/{holdId:guid}/project-git")]
    public async Task<IActionResult> SetProjectPolicy(Guid holdId, SaveProjectGitPolicy input, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        if (input.SubjectName?.Length > 120 || input.SubjectName?.Any(char.IsControl) == true)
            throw Failure(400, "Fagets navn skal stå på én linje og må højst være 120 tegn.");
        var binding = input.BindingId == Guid.Empty && github.ManagedGit
            ? await new ProjectGitService(db, github).DefaultBindingAsync(holdId, true, ct)
            : await OwnBinding(holdId, input.BindingId, ct);
        if (binding == null) return NotFound();
        var existing = await db.ProjectGitPolicies.SingleOrDefaultAsync(p => p.HoldId == holdId, ct);
        if (input.Version != (existing?.Version ?? 0)) throw Failure(409, "Git-indstillingerne er ændret. Hent dem igen.");
        var replacement = await ProjectGitService.MakePolicyAsync(github, binding, input.AllowEmpty, input.Templates, ct);
        replacement.Paused = input.Paused;
        var settings = await db.ProjectHoldSettings.SingleOrDefaultAsync(s => s.HoldId == holdId, ct);
        var subject = string.IsNullOrWhiteSpace(input.SubjectName) ? null : input.SubjectName.Trim();
        if (settings == null && subject != null)
        {
            settings = new ProjectHoldSettings { HoldId = holdId, TeacherSub = Subject, RequestId = Guid.NewGuid() };
            db.ProjectHoldSettings.Add(settings);
        }
        if (settings != null)
        {
            settings.SubjectName = subject;
            settings.AllowEmpty = input.AllowEmpty;
            settings.Templates = string.Join('\n', ProjectGitService.Options(replacement).Select(x => x.FullName));
            settings.Version++;
        }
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
        ProjectGitService.RequireDestination(binding);
        return Ok(await github.CreateTemplateAsync(Credential(binding), input, ct));
    }

    [HttpGet("projects/{id:guid}")]
    public async Task<IActionResult> ProjectGit(Guid id, CancellationToken ct)
    {
        var projects = new ProjectAccess(db);
        if (!await projects.CanReadAsync(id, User, ct)) return NotFound();
        return Ok(await new ProjectGitService(db, github).StateAsync(id, Subject, await projects.CanEditAsync(id, User, ct), ct,
            await projects.CanManageAsync(id, User, ct)));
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

    [HttpGet("projects/{id:guid}/files")]
    public Task<IActionResult> ProjectFiles(Guid id, [FromQuery] string? path, CancellationToken ct) =>
        ReadProjectContent(id, path ?? "", preview: false, ct);

    [HttpGet("projects/{id:guid}/file")]
    public Task<IActionResult> ProjectFile(Guid id, [FromQuery] string? path, CancellationToken ct) =>
        ReadProjectContent(id, path ?? "", preview: true, ct);

    private async Task<IActionResult> ReadProjectContent(Guid id, string path, bool preview, CancellationToken ct)
    {
        var sub = Subject;
        var managed = access.AccessibleHolds(User, manageOnly: true).Select(h => h.Id);
        var grants = from grant in db.ProjectGitGrants
                     join account in db.GitHubAccountProfiles on new { grant.UserSub, grant.GitHubId } equals new { account.UserSub, account.GitHubId }
                     where grant.ProjectId == id && grant.UserSub == sub && grant.Status == "active"
                     select (long?)grant.GitHubId;
        var sources = from project in new ProjectAccess(db).ReadableProjects(User)
                      join repo in db.ProjectRepositories on project.Id equals repo.ProjectId
                      join binding in db.ClassroomBindings.AsNoTracking() on repo.BindingId equals binding.Id
                      where project.Id == id && binding.HoldId == project.HoldId
                      select new
                      {
                          repo.RepositoryId, repo.IsPublic, repo.TeamId, Binding = binding,
                          RequiresTeam = !repo.IsPublic && !managed.Contains(project.HoldId),
                          Account = project.GitPaused ? null : grants.FirstOrDefault()
                      };
        var source = await sources.SingleOrDefaultAsync(ct);
        if (source is null) return NotFound();
        if (source.RepositoryId is not long repositoryId) throw Failure(409, "Projektets repository er endnu ikke klar.");
        var org = Credential(source.Binding);
        // A student can lose the GitHub team membership before the local grant is updated.
        if (source.RequiresTeam && (source.TeamId is not long team || source.Account is not long githubId ||
            !await github.TeamAccessActiveAsync(org, team, githubId, ct)))
            throw Failure(403, "Bekræft din GitHub-adgang for at se filer i det private repo.");
        object result = preview
            ? await github.ProjectFileAsync(org, repositoryId, source.IsPublic, path, ct)
            : await github.ProjectFilesAsync(org, repositoryId, source.IsPublic, path, ct);
        // A grant, account or project membership can be revoked while GitHub is responding.
        if (!await sources.AnyAsync(s => s.RepositoryId == repositoryId && s.IsPublic == source.IsPublic &&
            s.Binding.Id == source.Binding.Id && (!s.RequiresTeam || source.RequiresTeam &&
                s.TeamId == source.TeamId && s.Account == source.Account), ct)) return NotFound();
        return Ok(result);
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
