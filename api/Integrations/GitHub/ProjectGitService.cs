using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class ProjectGitService(AppDbContext db, GitHubClassroomClient github)
{
    internal static ClassroomGitHubOrganization Credential(ClassroomOrganizationBinding b) =>
        new(b.OrganizationId, b.Login, b.TeacherGitHubId, b.TeacherSub, b.ProtectedToken);
    internal static ProjectGitTemplate[] Options(ProjectGitPolicy? policy) =>
        policy == null ? [] : JsonSerializer.Deserialize<ProjectGitTemplate[]>(policy.TemplatesJson) ?? [];

    public static async Task<ProjectGitPolicy> MakePolicyAsync(GitHubClassroomClient github, ClassroomOrganizationBinding binding,
        bool allowEmpty, string[] templates, CancellationToken ct)
    {
        if (templates == null || templates.Length > 20 || templates.Any(string.IsNullOrWhiteSpace) || !allowEmpty && templates.Length == 0)
            throw new ClassroomGitHubException(400, "Vælg mindst én mulighed og højst 20 skabeloner.");
        var org = Credential(binding);
        await github.ValidateDestinationAsync(org, ct);
        var options = new List<ProjectGitTemplate>();
        foreach (var name in templates.Select(t => t.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
            options.Add(await github.DescribeTemplateAsync(org, name, ct));
        return new()
        {
            HoldId = binding.HoldId, BindingId = binding.Id, AllowEmpty = allowEmpty,
            AutoProvision = (allowEmpty ? 1 : 0) + options.Count == 1,
            TemplatesJson = JsonSerializer.Serialize(options), Version = 1
        };
    }

    public static async Task<bool> AttachLegacyAsync(AppDbContext db, Guid projectId, Guid workspaceId, CancellationToken ct)
    {
        var row = await (from w in db.ClassroomWorkspaces
                         join a in db.ClassroomAssignments on w.QuestId equals a.QuestId
                         join p in db.GroupProjects on w.GroupId equals p.GroupId
                         where w.Id == workspaceId && p.Id == projectId && p.HoldId == a.Quest.HoldId &&
                            p.HoldId == a.Binding.HoldId && w.RepositoryId > 0
                         select new { Workspace = w, a.BindingId }).SingleOrDefaultAsync(ct);
        if (row == null) return false;
        var legacy = row.Workspace;
        var existing = db.ProjectRepositories.Local.FirstOrDefault(r => r.ProjectId == projectId || r.RepositoryId == legacy.RepositoryId)
            ?? await db.ProjectRepositories.FirstOrDefaultAsync(r => r.ProjectId == projectId || r.RepositoryId == legacy.RepositoryId, ct);
        if (existing != null) return existing.ProjectId == projectId && existing.RepositoryId == legacy.RepositoryId;
        db.ProjectRepositories.Add(new()
        {
            ProjectId = projectId, BindingId = row.BindingId, RepositoryId = legacy.RepositoryId, TeamId = legacy.TeamId,
            FullName = legacy.FullName, Url = legacy.Url, Template = legacy.Template, Status = "pending", Version = 1
        });
        if (legacy.TeamId.HasValue)
        {
            var grants = await db.ClassroomEnrollments.Where(e => e.WorkspaceId == legacy.Id && e.Status == "active")
                .Select(e => new ProjectGitGrant { ProjectId = projectId, UserSub = e.UserSub, GitHubId = e.GitHubId, Status = "active" })
                .ToArrayAsync(ct);
            db.ProjectGitGrants.AddRange(grants);
        }
        return true;
    }

    // One immutable commit link on each revision. Never guess a hash when GitHub is unavailable.
    public static async Task<bool> CaptureCommitAsync(AppDbContext db, GitHubClassroomClient? github, Guid projectId,
        SubmissionRevision revision, CancellationToken ct)
    {
        var row = await (from r in db.ProjectRepositories join b in db.ClassroomBindings on r.BindingId equals b.Id
                         where r.ProjectId == projectId select new { r.RepositoryId, Binding = b }).SingleOrDefaultAsync(ct);
        if (row == null)
        {
            if (!await db.GroupProjects.AnyAsync(p => p.Id == projectId && !p.GitPaused &&
                db.ProjectGitPolicies.Any(x => x.HoldId == p.HoldId), ct)) return false;
            if (revision.GitHubCommitUrl == null) revision.GitHubCaptureStatus = "unavailable";
            return true;
        }
        if (revision.GitHubCommitUrl != null) return true;
        revision.GitHubCaptureStatus = "unavailable";
        if (github == null || row.RepositoryId is not long id) return true;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            revision.GitHubCommitUrl = await github.GetSubmissionCommitAsync(Credential(row.Binding), id, budget.Token);
            revision.GitHubCaptureStatus = revision.GitHubCommitUrl == null ? "empty" : "captured";
        }
        catch (Exception ex) when (ex is ClassroomGitHubException or HttpRequestException ||
            ex is OperationCanceledException && !ct.IsCancellationRequested) { }
        return true;
    }

    internal async Task<ProjectGitState> StateAsync(Guid id, Guid sub, bool canEdit, CancellationToken ct)
    {
        var project = await db.GroupProjects.AsNoTracking().SingleAsync(p => p.Id == id, ct);
        var policy = await db.ProjectGitPolicies.AsNoTracking().SingleOrDefaultAsync(p => p.HoldId == project.HoldId, ct);
        var repo = await db.ProjectRepositories.AsNoTracking().SingleOrDefaultAsync(r => r.ProjectId == id, ct);
        var roster = await db.LearningGroupMembers.Where(m => m.GroupId == id && m.Membership.HoldId == project.HoldId)
            .Select(m => new { m.Membership.UserSub, m.Membership.DisplayName }).ToArrayAsync(ct);
        var grants = await db.ProjectGitGrants.AsNoTracking().Where(g => g.ProjectId == id).ToDictionaryAsync(g => g.UserSub, ct);
        var members = roster.Select(m => new ProjectGitMember(m.DisplayName ?? "Elev",
            m.UserSub.HasValue ? grants.GetValueOrDefault(m.UserSub.Value)?.Status ?? "unlinked" : "shadow",
            m.UserSub == sub)).ToArray();
        var disabled = policy?.Paused == true || await db.ProjectHoldSettings.AnyAsync(p => p.HoldId == project.HoldId && p.AutomationPaused, ct);
        var status = project.Archived ? "archived" : project.GitPaused || disabled && repo?.RepositoryId == null ? "paused" :
            repo?.Status ?? (policy == null ? "setup" : policy.AutoProvision ? "pending" : "choice");
        if (status == "ready" && members.Any(m => m.Status != "active")) status = "access";
        return new(status, repo?.Error, repo?.FullName, repo?.Url, repo?.DefaultBranch, repo?.Template,
            policy?.AllowEmpty == true, repo == null ? Options(policy) : [], policy?.Version ?? 0, members,
            canEdit && !project.Archived && status != "paused");
    }

    // The policy lock serializes changes to the offer. The group lock also covers Classroom acceptance.
    internal async Task<ProjectRepository?> ReserveAsync(Guid id, ChooseProjectRepository? choice, CancellationToken ct)
    {
        await db.LearningGroups.Where(g => g.Id == id).ExecuteUpdateAsync(s => s.SetProperty(g => g.Name, g => g.Name), ct);
        var project = await ProjectAccess.Active(db).AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (project == null || project.Archived || project.GitPaused) return null;
        var repo = await db.ProjectRepositories.SingleOrDefaultAsync(r => r.ProjectId == id, ct);
        if (repo?.RepositoryId == null && await db.ProjectHoldSettings.AnyAsync(p => p.HoldId == project.HoldId && p.AutomationPaused, ct))
            throw new ClassroomGitHubException(409, "Underviseren har sat holdets automatik på pause.");
        if (repo != null)
        {
            if (repo.RepositoryId == null && await db.ProjectGitPolicies.AnyAsync(p => p.HoldId == project.HoldId && p.Paused, ct)) return null;
            if (choice != null && !string.Equals(repo.Template, choice.Template, StringComparison.OrdinalIgnoreCase))
                throw new ClassroomGitHubException(409, "Gruppen har allerede valgt et andet udgangspunkt. Opdatér visningen.");
            return repo;
        }
        await db.ProjectGitPolicies.Where(p => p.HoldId == project.HoldId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Version, p => p.Version), ct);
        var policy = await db.ProjectGitPolicies.AsNoTracking().SingleOrDefaultAsync(p => p.HoldId == project.HoldId, ct);
        if (policy == null || policy.Paused || choice == null && !policy.AutoProvision) return null;
        if (choice != null && choice.Version != policy.Version)
            throw new ClassroomGitHubException(409, "Underviseren har ændret valgmulighederne. Opdatér, og vælg igen.");
        var options = Options(policy);
        var selected = choice == null ? options.SingleOrDefault()?.FullName : choice.Template;
        if (selected == null ? !policy.AllowEmpty : !options.Any(x => x.FullName == selected))
            throw new ClassroomGitHubException(400, "Vælg en af holdets muligheder.");
        repo = new() { ProjectId = id, BindingId = policy.BindingId, Template = selected, Version = 1 };
        db.ProjectRepositories.Add(repo);
        await db.SaveChangesAsync(ct);
        return repo;
    }

    internal async Task<ProjectRepository?> EnsureAsync(Guid id, ChooseProjectRepository? choice, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var repo = await ReserveAsync(id, choice, ct);
        await tx.CommitAsync(ct);
        return repo;
    }
}
