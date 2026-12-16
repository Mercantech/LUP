using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class ProjectGitService
{
    internal static IQueryable<ClassroomOrganizationBinding> Destinations(AppDbContext context) =>
        context.ClassroomBindings.Where(b => b.OrganizationId == ProjectGitDefaults.OrganizationId &&
            b.Login.ToLower() == "mercantec-ghc");

    internal static void RequireDestination(ClassroomOrganizationBinding binding)
    {
        if (!ProjectGitDefaults.IsDestination(binding.OrganizationId, binding.Login))
            throw new ClassroomGitHubException(409, "Forbind Mercantec-GHC under Projektindstillinger, før der oprettes flere projektrepoer.");
    }

    internal static ClassroomOrganizationBinding ForHold(ClassroomOrganizationBinding source, Guid holdId) =>
        new()
        {
            Id = Guid.NewGuid(), HoldId = holdId, OrganizationId = source.OrganizationId, Login = source.Login,
            TeacherSub = source.TeacherSub, TeacherGitHubId = source.TeacherGitHubId,
            ProtectedToken = source.ProtectedToken, DisplayName = source.DisplayName
        };

    internal static ClassroomOrganizationBinding ManagedBinding(Guid holdId, GitHubClassroomClient client) =>
        new()
        {
            Id = Guid.NewGuid(), HoldId = holdId, OrganizationId = ProjectGitDefaults.OrganizationId,
            Login = ProjectGitDefaults.Organization, TeacherSub = Guid.Empty, TeacherGitHubId = client.ManagedAccountId
        };

    internal async Task<ClassroomOrganizationBinding?> DefaultBindingAsync(Guid holdId, bool managedOnly, CancellationToken ct)
    {
        var owner = await db.Hold.Where(h => h.Id == holdId).Select(h => h.Forloeb.CreatedBySub).SingleAsync(ct);
        var candidates = Destinations(db);
        if (!managedOnly && owner != Guid.Empty)
        {
            var local = await candidates.SingleOrDefaultAsync(b => b.HoldId == holdId && b.TeacherSub == owner, ct);
            if (local != null) return local;
        }
        if (github.ManagedGit)
        {
            var managed = await candidates.SingleOrDefaultAsync(b => b.HoldId == holdId && b.TeacherSub == Guid.Empty, ct);
            if (managed != null) return managed;
            var created = ManagedBinding(holdId, github);
            db.ClassroomBindings.Add(created);
            return created;
        }
        if (managedOnly || owner == Guid.Empty) return null;
        // A hold can only inherit a verified connection owned by its own creator.
        var source = await PreferredConnectionAsync(db, owner, ct);
        if (source == null) return null;
        var prior = await candidates.AsNoTracking().SingleOrDefaultAsync(b => b.Id == source && b.TeacherSub == owner, ct);
        if (prior == null) return null;
        var copy = ForHold(prior, holdId);
        db.ClassroomBindings.Add(copy);
        return copy;
    }

    internal static async Task<Guid?> PreferredConnectionAsync(AppDbContext context, Guid teacher, CancellationToken ct)
    {
        var choices = from b in Destinations(context) join h in context.Hold on b.HoldId equals h.Id
                      where b.TeacherSub == teacher && !h.Archived select new { b.Id, h.CreatedAtUtc };
        if (context.Database.IsNpgsql())
            return await choices.OrderByDescending(c => c.CreatedAtUtc).ThenBy(c => c.Id).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);
        return (await choices.ToListAsync(ct)).OrderByDescending(c => c.CreatedAtUtc).ThenBy(c => c.Id).FirstOrDefault()?.Id;
    }

    internal static IQueryable<GroupProject> AutomaticCandidates(AppDbContext context, bool managed)
    {
        var authorized = from b in Destinations(context) join h in context.Hold on b.HoldId equals h.Id
                         where b.TeacherSub != Guid.Empty && !h.Archived select b.TeacherSub;
        return context.GroupProjects.Where(p => p.AutomaticGit &&
            !context.ProjectGitPolicies.Any(x => x.HoldId == p.HoldId) &&
            !context.ProjectHoldSettings.Any(s => s.HoldId == p.HoldId &&
                (!s.AllowEmpty || s.AutomationPaused || s.Templates != "" && !p.DeferredStandardRepository)) &&
            !context.ClassroomWorkspaces.Any(w => w.GroupId == p.GroupId) &&
            (managed || authorized.Contains(p.Hold.Forloeb.CreatedBySub)));
    }

    internal async Task<string> RepositoryNameAsync(Guid id, CancellationToken ct)
    {
        var holdId = await db.GroupProjects.Where(p => p.Id == id).Select(p => p.HoldId).SingleAsync(ct);
        return (await RepositoryNamesAsync(db, holdId, [id], ct))[id];
    }

    internal static async Task<Dictionary<Guid, string>> RepositoryNamesAsync(AppDbContext db, Guid holdId,
        Guid[] ids, CancellationToken ct)
    {
        var sources = await db.GroupProjects.Where(p => p.HoldId == holdId && ids.Contains(p.Id)).Select(p => new
        {
            p.Id, GroupName = p.Group.Name, HoldName = p.Hold.Name, Plan = p.Hold.Forloeb.Name,
            Subject = db.ProjectHoldSettings.Where(x => x.HoldId == p.HoldId).Select(x => x.SubjectName).FirstOrDefault(),
            Course = (from link in db.GroupProjectCourses join c in db.TeachingCourses on link.CourseId equals c.Id
                      where link.ProjectId == p.Id && c.HoldId == p.HoldId && !c.Archived
                      orderby c.Title, c.Id select c.Title).FirstOrDefault()
        }).ToArrayAsync(ct);
        // All groups in a round share the same hold and curriculum.
        var subjects = string.IsNullOrWhiteSpace(sources.First().Subject)
            ? await db.HoldLearningGoals.Where(goal => goal.HoldId == holdId && goal.SubjectName.Trim() != "")
                .Select(goal => goal.SubjectName.Trim()).Distinct().Take(2).ToArrayAsync(ct)
            : [];
        return sources.ToDictionary(source => source.Id, source =>
        {
            var subject = new[] { source.Subject, subjects.Length == 1 ? subjects[0] : null, source.Course, source.Plan, source.HoldName }
                .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "Projekt";
            return ProjectNames.Repository(subject, source.GroupName, source.Id);
        });
    }

    private async Task<ProjectRepository?> AutomaticReservationAsync(GroupProject project, CancellationToken ct)
    {
        if (!project.AutomaticGit || await db.ClassroomWorkspaces.AnyAsync(w => w.GroupId == project.GroupId, ct)) return null;
        var settings = await db.ProjectHoldSettings.AsNoTracking().SingleOrDefaultAsync(s => s.HoldId == project.HoldId, ct);
        // A deferred template decision must never be replaced with an empty repo.
        if (settings is { AllowEmpty: false } || !project.DeferredStandardRepository && !string.IsNullOrWhiteSpace(settings?.Templates)) return null;
        var binding = await DefaultBindingAsync(project.HoldId, false, ct);
        if (binding == null) return null;
        var reserved = new ProjectRepository
        {
            ProjectId = project.Id, BindingId = binding.Id, IsPublic = true, Version = 1,
            ProvisionName = await RepositoryNameAsync(project.Id, ct)
        };
        db.ProjectRepositories.Add(reserved);
        await db.SaveChangesAsync(ct);
        return reserved;
    }
}
