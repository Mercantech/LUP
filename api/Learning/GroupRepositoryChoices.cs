using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

internal static class GroupRepositoryChoices
{
    internal static async Task<GroupRepositoryOffer> OfferAsync(AppDbContext db, Guid holdId,
        GitHubClassroomClient? github, CancellationToken ct) => (await LoadAsync(db, holdId, github, ct)).Offer;

    internal static async Task<(GroupRepositoryOffer Offer, Guid? Binding)> LoadAsync(AppDbContext db,
        Guid holdId, GitHubClassroomClient? github, CancellationToken ct)
    {
        var settings = await db.ProjectHoldSettings.AsNoTracking().SingleOrDefaultAsync(s => s.HoldId == holdId, ct);
        var policy = await db.ProjectGitPolicies.AsNoTracking().SingleOrDefaultAsync(p => p.HoldId == holdId, ct);
        var paused = settings?.AutomationPaused == true || policy?.Paused == true;
        if (policy == null)
        {
            var owner = await db.Hold.Where(h => h.Id == holdId).Select(h => h.Forloeb.CreatedBySub).SingleAsync(ct);
            var ready = github?.ManagedGit == true || owner != Guid.Empty &&
                await ProjectGitService.PreferredConnectionAsync(db, owner, ct) != null;
            return (new(0, settings?.AllowEmpty ?? true, [], paused, !ready || !string.IsNullOrWhiteSpace(settings?.Templates)), null);
        }

        var binding = await ProjectGitService.Destinations(db).AsNoTracking()
            .Where(b => b.HoldId == holdId && b.Id == policy.BindingId)
            .Select(b => new { b.Id, b.TeacherSub }).SingleOrDefaultAsync(ct);
        bool managed = binding?.TeacherSub == Guid.Empty;
        if (binding == null || managed && github?.ManagedGit != true)
            return (new(policy.Version, policy.AllowEmpty, [], paused, true), null);

        var templates = ProjectGitService.Options(policy);
        if (managed)
            templates = templates.Where(t => github!.ManagedTemplates.Contains(t.FullName, StringComparer.OrdinalIgnoreCase)).ToArray();
        return (new(policy.Version, policy.AllowEmpty, templates, paused, false), binding.Id);
    }
}
