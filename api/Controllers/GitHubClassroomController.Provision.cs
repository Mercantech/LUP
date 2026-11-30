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
        var workspaceId = await db.ClassroomEnrollments.Where(e => e.Id == enrollmentId && e.QuestId == questId)
            .Select(e => (Guid?)e.WorkspaceId).SingleOrDefaultAsync(ct);
        if (workspaceId is null) return NotFound();
        await db.ClassroomWorkspaces.Where(w => w.Id == workspaceId)
            .ExecuteUpdateAsync(set => set.SetProperty(w => w.OwnerKey, w => w.OwnerKey), ct);
        var e = await db.ClassroomEnrollments.Include(x => x.Workspace).SingleAsync(x => x.Id == enrollmentId, ct);
        if (!reopen && e.UserSub != Subject) return NotFound();
        var a = await Assignments().SingleAsync(x => x.QuestId == questId, ct);
        var w = e.Workspace;
        if (w.GroupId is Guid gid)
            await db.LearningGroups.Where(g => g.Id == gid).ExecuteUpdateAsync(set => set.SetProperty(g => g.Name, g => g.Name), ct);
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM memberships WHERE \"HoldId\" = {a.Quest.HoldId} AND \"UserSub\" = {e.UserSub} FOR SHARE", ct);
        await CheckParticipation(a, e.UserSub, w.GroupId, ct);
        if (!reopen && e.Status == "active") return await Get(questId, ct);
        try
        {
            var org = Credential(a.Binding);
            var repo = await github.ProvisionRepositoryAsync(org, w.RepositoryName, w.Template, w.IsPrivate, w.Id, w.RepositoryId, ct);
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
                    await github.GrantTeamAccessAsync(org, teamId, repo.Id, e.GitHubId, w.StudentCreated && w.CreatedBySub == e.UserSub, ct);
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
