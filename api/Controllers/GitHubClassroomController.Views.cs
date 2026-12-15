using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text.Json;
using Mercantec.Tech.Api.Classroom;
using Mercantec.Tech.Api.Auth;
using Microsoft.Extensions.Caching.Memory;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class GitHubClassroomController
{
    private IQueryable<ClassroomAssignment> Assignments() => db.ClassroomAssignments.AsNoTracking().Include(a => a.Quest).Include(a => a.Binding);
    private static GitHubClassroomEnrollment Enrollment(ClassroomEnrollment e, bool manage = true, string? gitHubLogin = null)
    {
        var showRepository = manage || e.Status == "active";
        return new(e.Id, e.GitHubId, e.Workspace.GroupId, e.Status, e.Error, showRepository ? e.Workspace.FullName : null,
            showRepository ? e.Workspace.Url : null, showRepository ? e.Workspace.SubmissionId : null, e.StartedAtUtc, e.AcceptedAtUtc, gitHubLogin);
    }
    private static GitHubClassroomAssignment View(ClassroomAssignment a, bool manage, ClassroomEnrollment? e) =>
        new(a.QuestId, a.Quest.HoldId, a.Quest.Title, a.Quest.SubmissionMode, manage, a.BindingId, a.Binding.Login,
            a.Template, e?.Workspace.RepositoryId != null ? e.Workspace.IsPrivate :
                a.Quest.SubmissionMode != "group" && e?.Workspace.GroupId == null && a.IsPrivate,
            manage ? a.InviteToken : null, e is null ? null : Enrollment(e, manage),
            manage ? a.RosterId : null, a.EnforceRoster, a.Slug, a.MaxTeamSize, a.AllowStudentGroups, a.Archived);
    private IQueryable<ClassroomEnrollment> OwnEnrollments() => ClassroomEnrollments.ForStudent(db, Subject);

    [HttpGet("quests/{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var quest = await db.LearningQuests.AsNoTracking().SingleOrDefaultAsync(q => q.Id == id, ct);
        if (quest is null || !await access.CanAccessAsync(quest.HoldId, User, ct)) return NotFound();
        var manage = await access.CanManageAsync(quest.HoldId, User, ct);
        if (!manage && !await new QuestAudienceAccess(db).CanReadAsync(quest, Subject, ct)) return NotFound();
        var a = await Assignments().SingleOrDefaultAsync(x => x.QuestId == id, ct);
        return a is null ? NoContent() : Ok(View(a, manage, await OwnEnrollments().SingleOrDefaultAsync(e => e.QuestId == id, ct)));
    }

    [HttpGet("invite/{token}")]
    public async Task<IActionResult> Invite(string token, CancellationToken ct)
    {
        var id = await db.ClassroomAssignments.Where(a => a.InviteToken == token || a.Slug == token)
            .Select(a => (Guid?)a.QuestId).SingleOrDefaultAsync(ct);
        return id is Guid questId ? await Get(questId, ct) : NotFound();
    }

    [HttpGet("holds/{holdId:guid}/assignments")]
    public async Task<IActionResult> Hold(Guid holdId, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(holdId, User, ct)) return NotFound();
        var manage = await access.CanManageAsync(holdId, User, ct);
        var visible = db.LearningQuests.Where(q => q.HoldId == holdId);
        if (!manage) visible = new QuestAudienceAccess(db).Readable(visible, Subject);
        var ids = visible.Select(q => q.Id);
        var rows = await Assignments().Where(a => ids.Contains(a.QuestId)).OrderBy(a => a.Quest.Title).ToArrayAsync(ct);
        var own = await OwnEnrollments().Where(e => ids.Contains(e.QuestId)).ToDictionaryAsync(e => e.QuestId, ct);
        return Ok(rows.Select(a => View(a, manage, own.GetValueOrDefault(a.QuestId))).ToArray());
    }

    [HttpGet("mine")]
    public async Task<IActionResult> Mine(CancellationToken ct)
    {
        var visible = new QuestAudienceAccess(db).Readable(db.LearningQuests, Subject).Select(q => q.Id);
        var own = await OwnEnrollments().Where(e => visible.Contains(e.QuestId)).ToDictionaryAsync(e => e.QuestId, ct);
        var ids = own.Keys.ToArray();
        var rows = await Assignments().Where(a => ids.Contains(a.QuestId)).OrderBy(a => a.Quest.Title).ToArrayAsync(ct);
        return Ok(rows.Select(a => View(a, false, own[a.QuestId])).ToArray());
    }

    [HttpGet("quests/{id:guid}/groups")]
    public async Task<IActionResult> Groups(Guid id, CancellationToken ct, [FromQuery] long? githubId = null)
    {
        var a = await Assignments().SingleOrDefaultAsync(x => x.QuestId == id, ct);
        if (a is null || !await access.CanAccessAsync(a.Quest.HoldId, User, ct)) return NotFound();
        if (!await access.CanManageAsync(a.Quest.HoldId, User, ct))
        {
            if (a.Archived || !a.AllowStudentGroups ||
                !await new QuestAudienceAccess(db).AssignedTo(db.LearningQuests.Where(q => q.Id == id), Subject).AnyAsync(ct)) return NotFound();
            if (a.EnforceRoster && !await ClassroomRosterRules.AllowsAsync(db, a.Quest.HoldId, a.RosterId, User.FindFirstValue("email"), null, ct))
            {
                if (githubId is not long selected) throw Failure(403, "Vælg din GitHub-konto for at åbne grupperne.");
                await VerifiedAccount(selected, ct);
                await VerifyRoster(a, selected, ct);
            }
        }
        var groups = await db.ClassroomWorkspaces.AsNoTracking().Where(w => w.QuestId == id && w.StudentCreated && w.Group != null)
            .OrderBy(w => w.Group!.Name).Select(w => new { Id = w.GroupId!.Value, w.Group!.Name,
                Members = w.Group.Members.Select(m => new { m.Membership.UserSub, m.Membership.DisplayName }).ToList() }).ToListAsync(ct);
        var accounts = await (from e in db.ClassroomEnrollments where e.QuestId == id
                              join p in db.GitHubAccountProfiles on new { e.UserSub, e.GitHubId } equals new { p.UserSub, p.GitHubId }
                              select new { e.UserSub, e.Workspace.GroupId, e.GitHubId, p.AuthLogin, p.PublicProfileJson })
            .ToDictionaryAsync(x => x.UserSub, ct);
        return Ok(groups.Select(g => new GitHubClassroomGroup(g.Id, g.Name, g.Members.Count, g.Members.Select(m =>
        {
            var profile = m.UserSub is Guid sub ? accounts.GetValueOrDefault(sub) : null;
            if (profile?.GroupId != g.Id) return new GitHubClassroomGroupMember(m.DisplayName ?? "Elev", null, null);
            using var json = profile.PublicProfileJson is string data ? JsonDocument.Parse(data) : null;
            return new GitHubClassroomGroupMember(m.DisplayName ?? "Elev", json?.RootElement.GetProperty("login").GetString() ?? profile.AuthLogin, profile.GitHubId);
        }).ToArray())).ToArray());
    }

    [HttpGet("quests/{id:guid}/dashboard")]
    public async Task<IActionResult> Dashboard(Guid id, CancellationToken ct)
    {
        var a = await Assignments().SingleOrDefaultAsync(x => x.QuestId == id, ct);
        if (a is null || !await access.CanManageAsync(a.Quest.HoldId, User, ct)) return NotFound();
        using var budget = ActivityBudget(ct);
        return Ok(await BuildDashboard(a, ct, budget.Token));
    }

    [HttpGet("holds/{holdId:guid}/dashboard")]
    public async Task<IActionResult> HoldDashboard(Guid holdId, Guid? organizationId, CancellationToken ct)
    {
        if (!await access.CanManageAsync(holdId, User, ct)) return NotFound();
        return await Dashboards(Assignments().Where(a => a.Quest.HoldId == holdId && (organizationId == null || a.BindingId == organizationId)), ct);
    }

    [HttpGet("dashboard")]
    public Task<IActionResult> AllDashboards(Guid? organizationId, Guid? questId, CancellationToken ct)
    {
        if (!UserClaims.IsTeacher(User)) return Task.FromResult<IActionResult>(Forbid());
        var manageable = access.AccessibleHolds(User, true).Select(h => h.Id);
        return Dashboards(Assignments().Where(a => manageable.Contains(a.Quest.HoldId) &&
            (organizationId == null || a.BindingId == organizationId) && (questId == null || a.QuestId == questId)), ct);
    }

    private async Task<IActionResult> Dashboards(IQueryable<ClassroomAssignment> query, CancellationToken ct)
    {
        var assignments = await query.OrderBy(a => a.Quest.Title).ToArrayAsync(ct);
        var rows = new List<GitHubClassroomDashboard>();
        using var budget = ActivityBudget(ct);
        foreach (var assignment in assignments) rows.Add(await BuildDashboard(assignment, ct, budget.Token));
        return Ok(rows);
    }

    private static CancellationTokenSource ActivityBudget(CancellationToken ct)
    {
        var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(15));
        return budget;
    }

    [HttpGet("workspaces/{id:guid}/repository")]
    public async Task<IActionResult> Repository(Guid id, CancellationToken ct)
    {
        var row = await (from w in db.ClassroomWorkspaces
                         join q in db.LearningQuests on w.QuestId equals q.Id
                         where w.Id == id select new { w.Url, q.HoldId }).SingleOrDefaultAsync(ct);
        if (row?.Url is null) return NotFound();
        if (!await access.CanManageAsync(row.HoldId, User, ct) &&
            !await OwnEnrollments().AnyAsync(e => e.WorkspaceId == id && e.Status == "active", ct)) return NotFound();
        return Ok(new GitHubClassroomRepositoryLink(row.Url));
    }

    private async Task<GitHubClassroomDashboard> BuildDashboard(ClassroomAssignment a, CancellationToken ct, CancellationToken activityToken)
    {
        var id = a.QuestId;
        var members = await new QuestAudienceAccess(db).ExpectedMembersAsync(a.Quest, ct);
        var enrollments = await db.ClassroomEnrollments.AsNoTracking().Include(e => e.Workspace).Where(e => e.QuestId == id)
            .ToDictionaryAsync(e => e.UserSub, ct);
        var profiles = await (from e in db.ClassroomEnrollments where e.QuestId == id
                              join p in db.GitHubAccountProfiles on new { e.UserSub, e.GitHubId } equals new { p.UserSub, p.GitHubId }
                              select new { p.UserSub, p.AuthLogin, p.PublicProfileJson }).ToArrayAsync(ct);
        var logins = profiles.ToDictionary(p => p.UserSub, p =>
        {
            using var data = p.PublicProfileJson is string profile ? JsonDocument.Parse(profile) : null;
            return data?.RootElement.GetProperty("login").GetString() ?? p.AuthLogin;
        });
        var students = members.Select(m => new GitHubClassroomStudent(m.Id, m.DisplayName ?? "Elev", m.UserSub,
            m.UserSub is Guid sub && enrollments.TryGetValue(sub, out var e) ? Enrollment(e, gitHubLogin: logins.GetValueOrDefault(sub)) : null)).ToArray();
        var spaces = await db.ClassroomWorkspaces.AsNoTracking().Include(w => w.Group).Where(w => w.QuestId == id).ToListAsync(ct);
        var projectIds = spaces.Where(s => s.GroupId.HasValue).Select(s => s.GroupId!.Value).ToArray();
        var projectBindings = await (from r in db.ProjectRepositories.AsNoTracking()
                                     join b in db.ClassroomBindings.AsNoTracking() on r.BindingId equals b.Id
                                     where projectIds.Contains(r.ProjectId) && b.HoldId == a.Quest.HoldId
                                     select new { r.ProjectId, r.RepositoryId, Binding = b })
            .ToDictionaryAsync(r => r.ProjectId, ct);
        var rows = new GitHubClassroomRepository[spaces.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, spaces.Count), new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = ct }, async (i, cancel) =>
        {
            var w = spaces[i];
            ClassroomGitHubActivity? activity = null;
            string? error = null;
            if (w.RepositoryId is long repo)
            {
                var binding = w.GroupId is Guid group && projectBindings.TryGetValue(group, out var linked) && linked.RepositoryId == repo
                    ? linked.Binding : a.Binding;
                var key = ("classroom-activity", binding.Id, w.Id, repo);
                try
                {
                    if (activityCache?.TryGetValue(key, out activity) != true)
                    {
                        activityToken.ThrowIfCancellationRequested();
                        activity = await github.GetActivityAsync(Credential(binding), repo, w.CreatedAtUtc, activityToken);
                        activityCache?.Set(key, activity, TimeSpan.FromMinutes(2));
                    }
                }
                catch (ClassroomGitHubException ex) { error = ex.Message; }
                catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { error = "GitHub-aktiviteten kunne ikke hentes i tide. Opdatér oversigten."; }
            }
            rows[i] = new(w.Id, w.GroupId, w.Group?.Name, w.FullName, w.Url, activity?.CommitCount, activity?.LastCommitAt,
                activity?.CommitsByAuthor, activity?.Truncated ?? false, error, activity?.LastCommitMessage, activity?.LastCommitAuthor, activity?.LastCommitByAuthor, w.CreatedAtUtc);
        });
        return new GitHubClassroomDashboard(id, students, rows.OrderByDescending(r => r.LastCommitAt).ToArray(), a.Quest.Title, a.Quest.HoldId, a.Binding.Login, a.Template);
    }
}
