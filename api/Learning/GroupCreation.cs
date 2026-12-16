using System.Security.Cryptography;
using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Integrations.GitHub;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

internal static class GroupCreation
{
    internal sealed record Result(LearningGroup[] Groups, string? Error = null)
    {
        internal bool Conflict => Error is "batch_request_changed" or "repository_options_changed";
    }

    // One transaction for a manual group or a whole roulette round. No network calls under the lock.
    internal static async Task<Result> SaveAsync(AppDbContext db, LearningGroup[] groups, Guid? key,
        ChooseProjectRepository? choice, GitHubClassroomClient? github, CancellationToken ct)
    {
        var holdId = groups[0].HoldId;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Hold.Where(h => h.Id == holdId)
            .ExecuteUpdateAsync(set => set.SetProperty(h => h.Name, h => h.Name), ct);

        if (key.HasValue)
        {
            var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                holdId, choice, groups = groups.Select(g => new
                {
                    g.GroupSetId, g.Name, members = g.Members.Select(m => m.MembershipId).Order()
                })
            })));
            var prior = await db.LearningGroups.AsNoTracking().Include(g => g.Members).ThenInclude(m => m.Membership)
                .Where(g => g.HoldId == holdId && g.BatchRequestId == key).OrderBy(g => g.BatchOrdinal).ToArrayAsync(ct);
            if (prior.Length > 0)
                return prior.Length == groups.Length && prior.All(g => g.BatchFingerprint == fingerprint)
                    ? new(prior) : new([], "batch_request_changed");

            for (int i = 0; i < groups.Length; i++)
            {
                groups[i].BatchRequestId = key;
                groups[i].BatchOrdinal = i;
                groups[i].BatchFingerprint = fingerprint;
            }
        }

        if (groups[0].GroupSetId is { } setId && !await db.LearningGroupSets.AnyAsync(
            s => s.Id == setId && s.HoldId == holdId && !s.Archived, ct))
            return new([], "invalid_group_set");

        if (choice == null) return new([], "repository_required");
        await db.ProjectGitPolicies.Where(p => p.HoldId == holdId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Version, p => p.Version), ct);
        var (offer, binding) = await GroupRepositoryChoices.LoadAsync(db, holdId, github, ct);
        if (choice.Version != offer.Version) return new([], "repository_options_changed");
        if (choice.Template == null ? !offer.AllowEmpty : !offer.Templates.Any(t => t.FullName == choice.Template))
            return new([], "invalid_repository");

        db.LearningGroups.AddRange(groups);
        await db.SaveChangesAsync(ct);
        if (binding is { } bindingId)
        {
            var names = await ProjectGitService.RepositoryNamesAsync(db, holdId, groups.Select(g => g.Id).ToArray(), ct);
            foreach (var group in groups)
                db.ProjectRepositories.Add(new()
                {
                    ProjectId = group.Id, BindingId = bindingId, Template = choice.Template,
                    IsPublic = true, Version = 1, ProvisionName = names[group.Id]
                });
        }
        else
        {
            // A hold without a verified policy can only offer an explicit standard repository.
            var projects = db.GroupProjects.Local.ToDictionary(p => p.Id);
            foreach (var group in groups) projects[group.Id].DeferredStandardRepository = true;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(groups);
    }
}
