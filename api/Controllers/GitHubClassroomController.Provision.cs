using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class GitHubClassroomController
{
    [HttpPost("quests/{id:guid}/reopen/{enrollmentId:guid}")]
    public async Task<IActionResult> Reopen(Guid id, Guid enrollmentId, CancellationToken ct)
    {
        var hold = await db.ClassroomAssignments.Where(a => a.QuestId == id).Select(a => (Guid?)a.Quest.HoldId).SingleOrDefaultAsync(ct);
        if (hold is not Guid holdId || !await access.CanManageAsync(holdId, User, ct)) return NotFound();
        return await Provision(id, enrollmentId, reopen: true, ct);
    }

    private async Task<IActionResult> Provision(Guid questId, Guid enrollmentId, bool reopen, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Shared quest lock allows different students to provision concurrently. Editors and deletion take a write lock.
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM learning_quests WHERE \"Id\" = {questId} FOR SHARE", ct);
        var target = await db.ClassroomEnrollments.Where(e => e.Id == enrollmentId && e.QuestId == questId)
            .Select(e => new { e.WorkspaceId, e.Workspace.GroupId }).SingleOrDefaultAsync(ct);
        if (target is null) return NotFound();
        // Lock the group before a single workspace. A repo rename can update multiple quest links.
        if (target.GroupId is Guid gid)
            await db.LearningGroups.Where(g => g.Id == gid).ExecuteUpdateAsync(set => set.SetProperty(g => g.Name, g => g.Name), ct);
        await db.ClassroomWorkspaces.Where(w => w.Id == target.WorkspaceId)
            .ExecuteUpdateAsync(set => set.SetProperty(w => w.OwnerKey, w => w.OwnerKey), ct);
        var e = await db.ClassroomEnrollments.Include(x => x.Workspace).SingleAsync(x => x.Id == enrollmentId, ct);
        if (!reopen && e.UserSub != Subject) return NotFound();
        var a = await Assignments().SingleAsync(x => x.QuestId == questId, ct);
        var w = e.Workspace;
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM memberships WHERE \"HoldId\" = {a.Quest.HoldId} AND \"UserSub\" = {e.UserSub} FOR SHARE", ct);
        await CheckParticipation(a, e.UserSub, w.GroupId, ct);
        if (!reopen && e.Status == "active") return await Get(questId, ct);
        try
        {
            var org = Credential(a.Binding);
            ProjectRepository? shared = null;
            if (w.GroupId is Guid projectId && await db.GroupProjects.AnyAsync(p => p.Id == projectId, ct))
            {
                if (!await ProjectAccess.Active(db).AnyAsync(p => p.Id == projectId && !p.GitPaused, ct))
                    throw Failure(409, "Projektet er arkiveret eller afventer underviserens valg af repository.");
                var projectGit = new ProjectGitService(db, github);
                shared = await projectGit.ReserveAsync(projectId, null, ct, classroom: true);
                if (shared == null)
                {
                    if (await db.ProjectGitPolicies.AnyAsync(p => p.HoldId == a.Quest.HoldId, ct))
                        throw Failure(409, "Gruppen skal først vælge repository på projektsiden.");
                    // A standalone GitHub assignment may be the group's first entry point.
                    if (w.RepositoryId != null)
                    {
                        if (!await ProjectGitService.AttachLegacyAsync(db, projectId, w.Id, ct))
                            throw Failure(409, "Underviseren skal afklare det eksisterende GitHub-repository.");
                        await db.SaveChangesAsync(ct);
                    }
                    else
                    {
                        ProjectGitService.RequireDestination(a.Binding);
                        if (await db.ProjectHoldSettings.AnyAsync(s => s.HoldId == a.Quest.HoldId &&
                                (!s.AllowEmpty || s.Templates != ""), ct))
                            throw Failure(409, "Underviseren skal først bekræfte holdets skabeloner.");
                        db.ProjectRepositories.Add(new() { ProjectId = projectId, BindingId = a.BindingId, Template = w.Template, IsPublic = true,
                            ProvisionName = await projectGit.RepositoryNameAsync(projectId, ct) });
                        await db.SaveChangesAsync(ct);
                    }
                }
                shared = await projectGit.SyncAsync(projectId, null, null, ct);
                if (shared?.Status != "ready") throw Failure(409, shared?.Error ?? "Projektets repository er ved at blive oprettet.");
                if (w.RepositoryId.HasValue && w.RepositoryId != shared.RepositoryId)
                    throw Failure(409, "Denne opgave har et andet historisk repository. Kontakt underviseren.");
                org = Credential(await db.ClassroomBindings.SingleAsync(b => b.Id == shared.BindingId, ct));
                w.TeamId = shared.TeamId;
                w.Template = shared.Template;
                w.IsPrivate = !shared.IsPublic;
            }
            var repo = shared == null
                ? await github.ProvisionRepositoryAsync(org, w.RepositoryName, w.Template, w.IsPrivate, w.Id, w.RepositoryId, ct)
                : new ClassroomGitHubRepository(shared.RepositoryId!.Value, shared.FullName!, shared.Url!);
            w.RepositoryId = repo.Id; w.FullName = repo.FullName; w.Url = repo.HtmlUrl;
            if (w.GroupId.HasValue && !w.TeamId.HasValue)
                w.TeamId = await github.EnsureTeamAsync(org, w.RepositoryName, w.Id, ct);
            if (reopen)
            {
                // A teacher can repair the workspace. Only the student's own live Auth session can authorize a grant.
                e.Status = "pending";
            }
            else
            {
                await VerifiedAccount(e.GitHubId, ct);
                await VerifyRoster(a, e.GitHubId, ct);
                if (w.TeamId is long teamId)
                {
                    ProjectGitGrant? grant = null;
                    if (shared != null)
                    {
                        grant = await db.ProjectGitGrants.SingleOrDefaultAsync(g => g.ProjectId == shared.ProjectId && g.UserSub == e.UserSub, ct);
                        if (grant != null && grant.GitHubId != e.GitHubId)
                            throw Failure(409, "Brug samme GitHub-konto som på projektet.");
                        if (grant == null)
                        {
                            grant = new() { ProjectId = shared.ProjectId, UserSub = e.UserSub, GitHubId = e.GitHubId };
                            db.ProjectGitGrants.Add(grant);
                        }
                    }
                    // A student-created group may share this team across many quests. Membership
                    // of a project team is controlled by LUP, including for the group's creator.
                    await github.GrantTeamAccessAsync(org, teamId, repo.Id, e.GitHubId,
                        shared == null && w.StudentCreated && w.CreatedBySub == e.UserSub, ct);
                    if (grant != null) grant.Status = "active";
                }
                else
                    await github.AddCollaboratorAsync(org, repo.Id, e.GitHubId, ct);
                await LinkSubmission(w, e.UserSub, ct);
                e.Status = "active";
                e.AcceptedAtUtc ??= DateTimeOffset.UtcNow;
            }
            e.Error = null;
        }
        catch (ClassroomGitHubException ex)
        {
            // Preserve durable GitHub IDs returned before a later step failed. Retry resumes this workspace.
            e.Status = "failed"; e.Error = ex.Message;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            throw;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return reopen ? NoContent() : await Get(questId, ct);
    }

    private async Task LinkSubmission(ClassroomWorkspace w, Guid sub, CancellationToken ct)
    {
        if (w.SubmissionId.HasValue) return;
        var draft = await db.QuestSubmissions.SingleOrDefaultAsync(s => s.QuestId == w.QuestId && s.OwnerKey == w.OwnerKey, ct);
        if (draft is null)
        {
            draft = new() { Id = Guid.NewGuid(), QuestId = w.QuestId, CreatedBySub = sub, GroupId = w.GroupId,
                OwnerKey = w.OwnerKey, DraftText = $"/github/repo/{w.Id:D}", UpdatedAtUtc = DateTimeOffset.UtcNow };
            db.QuestSubmissions.Add(draft);
        }
        w.SubmissionId = draft.Id;
    }
}
