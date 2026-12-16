using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Api.Learning;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class GitHubClassroomController
{
    [HttpGet("holds/{holdId:guid}/group-repositories")]
    public async Task<IActionResult> GroupRepositories(Guid holdId, CancellationToken ct)
    {
        if (!await CanManageGroupRepositories(holdId, ct)) return NotFound();
        return Ok(await GroupRepositoryChoices.OfferAsync(db, holdId, github, ct));
    }

    [HttpGet("holds/{holdId:guid}/group-repositories/preview")]
    [EnableRateLimiting("github-profile-sync")]
    public async Task<IActionResult> GroupRepositoryPreview(Guid holdId, [FromQuery] int? version,
        [FromQuery] string? template, CancellationToken ct)
    {
        if (!await CanManageGroupRepositories(holdId, ct)) return NotFound();
        if (string.IsNullOrWhiteSpace(template)) return NoContent();
        if (template.Length > 201) throw Failure(400, "Vælg en af holdets skabeloner.");

        var offer = await GroupRepositoryChoices.OfferAsync(db, holdId, github, ct);
        if (offer.Version != version || offer.NeedsSetup) throw GroupPolicyChanged();
        var chosen = offer.Templates.FirstOrDefault(t => t.FullName == template);
        if (chosen == null) throw Failure(400, "Vælg en af holdets skabeloner.");
        var bindings = from p in db.ProjectGitPolicies
                       join b in ProjectGitService.Destinations(db) on p.BindingId equals b.Id
                       where p.HoldId == holdId && b.HoldId == holdId && p.Version == version
                       select b.Id;
        var binding = await bindings.SingleOrDefaultAsync(ct);
        if (binding == Guid.Empty) throw GroupPolicyChanged();

        // Never pass teacher credentials to the preview client. Only the canonical
        // full name from the current hold policy may be queried on public GitHub.
        // Repeated manual groups on the same hold should not consume two public GitHub
        // requests each. A new policy, binding or hold never reuses a previous preview.
        var cacheKey = ("group-template", holdId, binding, offer.Version, chosen.FullName);
        var tree = activityCache?.Get<GroupRepositoryTree>(cacheKey);
        if (tree == null)
        {
            tree = await github.PublicTemplateTreeAsync(chosen.FullName, ct);
            activityCache?.Set(cacheKey, tree, TimeSpan.FromMinutes(2));
        }
        if (!await CanManageGroupRepositories(holdId, ct)) return NotFound();
        var current = await GroupRepositoryChoices.OfferAsync(db, holdId, github, ct);
        if (current.Version != version || current.NeedsSetup ||
            !current.Templates.Any(t => t.FullName == chosen.FullName) || !await bindings.AnyAsync(id => id == binding, ct))
            throw GroupPolicyChanged();
        return Ok(tree);
    }

    private Task<bool> CanManageGroupRepositories(Guid holdId, CancellationToken ct) =>
        access.AccessibleHolds(User, manageOnly: true).AnyAsync(h => h.Id == holdId && !h.Archived, ct);

    private static ClassroomGitHubException GroupPolicyChanged() =>
        Failure(409, "Holdets GitHub-indstillinger er ændret. Hent valgmulighederne igen.");
}
